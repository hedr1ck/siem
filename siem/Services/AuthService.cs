using System.Data;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using MySqlConnector;
using siem.Data;
using siem.Models;

namespace siem.Services;

/// <summary>
/// Handles user login, password hashing, lockout checks, role loading, and audit logging.
/// </summary>
public class AuthService
{
    private const string SeedPlaceholder = "__REPLACE_WITH_HASH_ON_APP_SEED__";

    private readonly DatabaseHelper _db;
    private readonly IPasswordHasher<UserAccount> _hasher;
    private readonly IConfiguration _config;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        DatabaseHelper db,
        IPasswordHasher<UserAccount> hasher,
        IConfiguration config,
        ILogger<AuthService> logger)
    {
        _db = db;
        _hasher = hasher;
        _config = config;
        _logger = logger;
    }

    /// <summary>
    /// Validates a user's username/email and password, and builds their authentication cookie claims.
    /// </summary>
    public async Task<LoginResult> LoginAsync(string identifier, string password, string? ipAddress)
    {
        identifier = identifier.Trim();
        if (string.IsNullOrEmpty(identifier) || string.IsNullOrEmpty(password))
        {
            return new LoginResult { Success = false, ErrorMessage = "Username and password are required." };
        }

        await using var conn = await _db.OpenConnectionAsync();

        UserAccount? user = null;
        bool isLocked = false;

        const string sql = @"
            SELECT id, username, email, password_hash, first_name, middle_name, last_name,
                   is_active, must_change_password, failed_login_attempts, lockout_until,
                   CASE WHEN lockout_until IS NOT NULL AND lockout_until > NOW() THEN 1 ELSE 0 END AS is_locked
            FROM users
            WHERE username = @identifier OR email = @identifier
            LIMIT 1;";

        await using (var cmd = new MySqlCommand(sql, conn))
        {
            cmd.Parameters.AddWithValue("@identifier", identifier);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                user = ReadUser(reader);
                isLocked = reader.GetInt32("is_locked") == 1;
            }
        }

        if (user == null)
        {
            await SaveAuditLogAsync(conn, null, "LOGIN_FAILED", "users", null, "Unknown user: " + identifier, ipAddress);
            return new LoginResult { Success = false, ErrorMessage = "Invalid username or password." };
        }

        if (!user.IsActive)
        {
            return new LoginResult { Success = false, ErrorMessage = "This account is inactive." };
        }

        if (isLocked)
        {
            return new LoginResult
            {
                Success = false,
                ErrorMessage = $"Account locked until {user.LockoutUntil:hh:mm tt} due to failed login attempts."
            };
        }

        if (user.PasswordHash == SeedPlaceholder)
        {
            return new LoginResult { Success = false, ErrorMessage = "Account password is not initialized yet." };
        }

        var check = _hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (check == PasswordVerificationResult.Failed)
        {
            int maxAttempts = _config.GetValue("Security:MaxFailedLoginAttempts", 5);
            int lockoutMinutes = _config.GetValue("Security:LockoutMinutes", 15);
            int attempts = user.FailedLoginAttempts + 1;
            bool shouldLock = attempts >= maxAttempts;

            const string failSql = @"
                UPDATE users
                SET failed_login_attempts = @attempts,
                    lockout_until = CASE WHEN @shouldLock = 1 THEN DATE_ADD(NOW(), INTERVAL @minutes MINUTE) ELSE NULL END
                WHERE id = @id;";

            await using (var failCmd = new MySqlCommand(failSql, conn))
            {
                failCmd.Parameters.AddWithValue("@attempts", attempts);
                failCmd.Parameters.AddWithValue("@shouldLock", shouldLock ? 1 : 0);
                failCmd.Parameters.AddWithValue("@minutes", lockoutMinutes);
                failCmd.Parameters.AddWithValue("@id", user.Id);
                await failCmd.ExecuteNonQueryAsync();
            }

            await SaveAuditLogAsync(conn, user.Id, "LOGIN_FAILED", "users", user.Id.ToString(), $"Attempts: {attempts}", ipAddress);

            return new LoginResult
            {
                Success = false,
                ErrorMessage = shouldLock
                    ? $"Too many failed attempts. Account locked for {lockoutMinutes} minutes."
                    : "Invalid username or password."
            };
        }

        // Reset failed attempts and save login timestamp
        const string successSql = @"
            UPDATE users
            SET failed_login_attempts = 0, lockout_until = NULL, last_login_at = NOW()
            WHERE id = @id;";

        await using (var okCmd = new MySqlCommand(successSql, conn))
        {
            okCmd.Parameters.AddWithValue("@id", user.Id);
            await okCmd.ExecuteNonQueryAsync();
        }

        var principal = await CreatePrincipalAsync(conn, user);
        if (principal == null)
        {
            return new LoginResult { Success = false, ErrorMessage = "No role assigned to this account." };
        }

        await SaveAuditLogAsync(conn, user.Id, "LOGIN_SUCCESS", "users", user.Id.ToString(), "Signed in", ipAddress);

        return new LoginResult
        {
            Success = true,
            MustChangePassword = user.MustChangePassword,
            UserPrincipal = principal
        };
    }

    /// <summary>
    /// Changes a user's password after verifying their current password.
    /// </summary>
    public async Task<PasswordChangeResult> ChangePasswordAsync(ulong userId, string currentPassword, string newPassword, string? ipAddress)
    {
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 8)
        {
            return new PasswordChangeResult { Success = false, ErrorMessage = "Password must be at least 8 characters." };
        }

        await using var conn = await _db.OpenConnectionAsync();
        var user = await GetUserByIdAsync(conn, userId);
        if (user == null)
        {
            return new PasswordChangeResult { Success = false, ErrorMessage = "User not found." };
        }

        var verify = _hasher.VerifyHashedPassword(user, user.PasswordHash, currentPassword);
        if (verify == PasswordVerificationResult.Failed)
        {
            return new PasswordChangeResult { Success = false, ErrorMessage = "Current password is incorrect." };
        }

        string newHash = _hasher.HashPassword(user, newPassword);
        const string sql = "UPDATE users SET password_hash = @hash, must_change_password = 0 WHERE id = @id;";
        await using (var cmd = new MySqlCommand(sql, conn))
        {
            cmd.Parameters.AddWithValue("@hash", newHash);
            cmd.Parameters.AddWithValue("@id", userId);
            await cmd.ExecuteNonQueryAsync();
        }

        await SaveAuditLogAsync(conn, userId, "PASSWORD_CHANGED", "users", userId.ToString(), "Password updated", ipAddress);
        return new PasswordChangeResult { Success = true };
    }

    /// <summary>
    /// Reloads claims for an already signed-in user (used after password change).
    /// </summary>
    public async Task<ClaimsPrincipal?> RefreshPrincipalAsync(ulong userId)
    {
        await using var conn = await _db.OpenConnectionAsync();
        var user = await GetUserByIdAsync(conn, userId);
        if (user == null || !user.IsActive)
        {
            return null;
        }

        return await CreatePrincipalAsync(conn, user);
    }

    /// <summary>
    /// Creates a new `users` record with a PBKDF2 password hash and assigns a role (useful for Admission student registration).
    /// Returns the new `users.id` inside the provided connection and transaction.
    /// </summary>
    public async Task<ulong> CreateUserAccountInTransactionAsync(
        MySqlConnection conn,
        MySqlTransaction tx,
        string username,
        string email,
        string tempPassword,
        string firstName,
        string? middleName,
        string lastName,
        string? contactNumber,
        string roleCode,
        ulong? createdByUserId)
    {
        var tempUser = new UserAccount
        {
            Username = username.Trim(),
            Email = email.Trim()
        };
        string passwordHash = _hasher.HashPassword(tempUser, tempPassword);

        const string insertUserSql = @"
            INSERT INTO users (username, email, password_hash, first_name, middle_name, last_name, contact_number, is_active, must_change_password)
            VALUES (@username, @email, @hash, @firstName, @middleName, @lastName, @contact, 1, 1);
            SELECT LAST_INSERT_ID();";

        ulong newUserId;
        await using (var cmd = new MySqlCommand(insertUserSql, conn, tx))
        {
            cmd.Parameters.AddWithValue("@username", tempUser.Username);
            cmd.Parameters.AddWithValue("@email", tempUser.Email);
            cmd.Parameters.AddWithValue("@hash", passwordHash);
            cmd.Parameters.AddWithValue("@firstName", firstName.Trim());
            cmd.Parameters.AddWithValue("@middleName", string.IsNullOrWhiteSpace(middleName) ? DBNull.Value : middleName.Trim());
            cmd.Parameters.AddWithValue("@lastName", lastName.Trim());
            cmd.Parameters.AddWithValue("@contact", string.IsNullOrWhiteSpace(contactNumber) ? DBNull.Value : contactNumber.Trim());
            newUserId = Convert.ToUInt64(await cmd.ExecuteScalarAsync());
        }

        const string assignRoleSql = @"
            INSERT INTO user_roles (user_id, role_id, assigned_by)
            SELECT @uid, id, @assignedBy
            FROM roles
            WHERE code = @roleCode
            LIMIT 1;";

        await using (var roleCmd = new MySqlCommand(assignRoleSql, conn, tx))
        {
            roleCmd.Parameters.AddWithValue("@uid", newUserId);
            roleCmd.Parameters.AddWithValue("@assignedBy", createdByUserId.HasValue ? createdByUserId.Value : DBNull.Value);
            roleCmd.Parameters.AddWithValue("@roleCode", roleCode);
            await roleCmd.ExecuteNonQueryAsync();
        }

        return newUserId;
    }

    /// <summary>
    /// Writes a record to `audit_logs`.
    /// </summary>
    public async Task LogActionAsync(ulong? userId, string action, string entity, string? entityId, string details, string? ipAddress)
    {
        await using var conn = await _db.OpenConnectionAsync();
        await SaveAuditLogAsync(conn, userId, action, entity, entityId, details, ipAddress);
    }

    /// <summary>
    /// Hashes placeholder passwords from `siem_seed.sql` at startup if `Seed:DefaultPassword` is set.
    /// </summary>
    public async Task InitializeSeedPasswordsAsync()
    {
        string? defaultPassword = _config["Seed:DefaultPassword"];
        if (string.IsNullOrWhiteSpace(defaultPassword))
        {
            return;
        }

        try
        {
            await using var conn = await _db.OpenConnectionAsync();
            var usersToHash = new List<UserAccount>();

            const string selectSql = @"
                SELECT id, username, email, password_hash, first_name, middle_name, last_name,
                       is_active, must_change_password, failed_login_attempts, lockout_until
                FROM users
                WHERE password_hash = @placeholder;";

            await using (var cmd = new MySqlCommand(selectSql, conn))
            {
                cmd.Parameters.AddWithValue("@placeholder", SeedPlaceholder);
                await using var reader = await cmd.ExecuteReaderAsync();
                while (await reader.ReadAsync())
                {
                    usersToHash.Add(ReadUser(reader));
                }
            }

            foreach (var user in usersToHash)
            {
                string hash = _hasher.HashPassword(user, defaultPassword);
                const string updateSql = "UPDATE users SET password_hash = @hash WHERE id = @id;";
                await using var updateCmd = new MySqlCommand(updateSql, conn);
                updateCmd.Parameters.AddWithValue("@hash", hash);
                updateCmd.Parameters.AddWithValue("@id", user.Id);
                await updateCmd.ExecuteNonQueryAsync();
            }

            if (usersToHash.Count > 0)
            {
                _logger.LogInformation("Initialized password hashes for {Count} seeded accounts.", usersToHash.Count);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Could not initialize seed passwords.");
        }
    }

    private static async Task<UserAccount?> GetUserByIdAsync(MySqlConnection conn, ulong userId)
    {
        const string sql = @"
            SELECT id, username, email, password_hash, first_name, middle_name, last_name,
                   is_active, must_change_password, failed_login_attempts, lockout_until
            FROM users WHERE id = @id LIMIT 1;";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@id", userId);
        await using var reader = await cmd.ExecuteReaderAsync();
        return await reader.ReadAsync() ? ReadUser(reader) : null;
    }

    private static async Task<ClaimsPrincipal?> CreatePrincipalAsync(MySqlConnection conn, UserAccount user)
    {
        const string roleSql = @"
            SELECT r.code, r.name
            FROM user_roles ur
            INNER JOIN roles r ON r.id = ur.role_id
            WHERE ur.user_id = @userId
            ORDER BY r.id;";

        var roleCodes = new List<string>();
        var roleNames = new List<string>();

        await using (var cmd = new MySqlCommand(roleSql, conn))
        {
            cmd.Parameters.AddWithValue("@userId", user.Id);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                roleCodes.Add(reader.GetString("code"));
                roleNames.Add(reader.GetString("name"));
            }
        }

        if (roleCodes.Count == 0)
        {
            return null;
        }

        var claims = new List<Claim>
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.FullName),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim("RoleDisplay", string.Join(", ", roleNames))
        };

        foreach (var code in roleCodes)
        {
            claims.Add(new Claim(ClaimTypes.Role, code));
        }

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        return new ClaimsPrincipal(identity);
    }

    private static UserAccount ReadUser(MySqlDataReader reader)
    {
        return new UserAccount
        {
            Id = reader.GetUInt64("id"),
            Username = reader.GetString("username"),
            Email = reader.GetString("email"),
            PasswordHash = reader.GetString("password_hash"),
            FirstName = reader.GetString("first_name"),
            MiddleName = reader.IsDBNull("middle_name") ? null : reader.GetString("middle_name"),
            LastName = reader.GetString("last_name"),
            IsActive = reader.GetBoolean("is_active"),
            MustChangePassword = reader.GetBoolean("must_change_password"),
            FailedLoginAttempts = reader.GetByte("failed_login_attempts"),
            LockoutUntil = reader.IsDBNull("lockout_until") ? null : reader.GetDateTime("lockout_until")
        };
    }

    private static async Task SaveAuditLogAsync(
        MySqlConnection conn,
        ulong? userId,
        string action,
        string entity,
        string? entityId,
        string details,
        string? ipAddress)
    {
        const string sql = @"
            INSERT INTO audit_logs (user_id, action, entity_name, entity_id, details, ip_address)
            VALUES (@userId, @action, @entity, @entityId, @details, @ip);";

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@userId", userId.HasValue ? userId.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("@action", action);
        cmd.Parameters.AddWithValue("@entity", entity);
        cmd.Parameters.AddWithValue("@entityId", (object?)entityId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@details", details);
        cmd.Parameters.AddWithValue("@ip", (object?)ipAddress ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }
}
