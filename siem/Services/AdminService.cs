using System.Data;
using Microsoft.AspNetCore.Identity;
using MySqlConnector;
using siem.Data;
using siem.Models;

namespace siem.Services;

/// <summary>
/// Handles System Administrator operations: user accounts, role assignments, system settings, academic terms, and audit logs.
/// </summary>
public class AdminService
{
    private readonly DatabaseHelper _db;
    private readonly IPasswordHasher<UserAccount> _hasher;

    public AdminService(DatabaseHelper db, IPasswordHasher<UserAccount> hasher)
    {
        _db = db;
        _hasher = hasher;
    }

    /// <summary>
    /// Returns all available system roles.
    /// </summary>
    public async Task<List<RoleOption>> GetRolesAsync()
    {
        var roles = new List<RoleOption>();
        await using var conn = await _db.OpenConnectionAsync();

        const string sql = "SELECT id, code, name FROM roles ORDER BY id;";
        await using var cmd = new MySqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            roles.Add(new RoleOption
            {
                Id = reader.GetByte("id"),
                Code = reader.GetString("code"),
                Name = reader.GetString("name")
            });
        }

        return roles;
    }

    /// <summary>
    /// Searches and lists users with their assigned roles.
    /// </summary>
    public async Task<List<AdminUserRow>> GetUsersAsync(string? search, string? roleCode)
    {
        var list = new List<AdminUserRow>();
        await using var conn = await _db.OpenConnectionAsync();

        const string sql = @"
            SELECT
                u.id,
                u.username,
                u.email,
                CONCAT(u.first_name, ' ', u.last_name) AS full_name,
                u.is_active,
                u.must_change_password,
                u.last_login_at,
                CASE WHEN u.lockout_until IS NOT NULL AND u.lockout_until > NOW() THEN 1 ELSE 0 END AS is_locked,
                COALESCE(GROUP_CONCAT(DISTINCT r.name ORDER BY r.id SEPARATOR ', '), 'None') AS role_names,
                COALESCE(GROUP_CONCAT(DISTINCT r.code ORDER BY r.id SEPARATOR ','), '') AS role_codes
            FROM users u
            LEFT JOIN user_roles ur ON ur.user_id = u.id
            LEFT JOIN roles r ON r.id = ur.role_id
            WHERE (@search = '' OR u.username LIKE @pattern OR u.email LIKE @pattern OR u.first_name LIKE @pattern OR u.last_name LIKE @pattern)
            GROUP BY u.id, u.username, u.email, u.first_name, u.last_name, u.is_active, u.must_change_password, u.last_login_at, u.lockout_until
            HAVING (@roleCode = '' OR FIND_IN_SET(@roleCode, role_codes) > 0)
            ORDER BY u.id DESC;";

        string cleanSearch = (search ?? "").Trim();
        string cleanRole = (roleCode ?? "").Trim();

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@search", cleanSearch);
        cmd.Parameters.AddWithValue("@pattern", "%" + cleanSearch + "%");
        cmd.Parameters.AddWithValue("@roleCode", cleanRole);

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            list.Add(new AdminUserRow
            {
                Id = reader.GetUInt64("id"),
                Username = reader.GetString("username"),
                Email = reader.GetString("email"),
                FullName = reader.GetString("full_name"),
                IsActive = reader.GetBoolean("is_active"),
                IsLockedOut = reader.GetInt32("is_locked") == 1,
                MustChangePassword = reader.GetBoolean("must_change_password"),
                LastLoginAt = reader.IsDBNull("last_login_at") ? null : reader.GetDateTime("last_login_at"),
                RoleNames = reader.GetString("role_names"),
                RoleCodesCsv = reader.GetString("role_codes")
            });
        }

        return list;
    }

    /// <summary>
    /// Loads a single user and their assigned role IDs for editing.
    /// </summary>
    public async Task<AdminUserDetail?> GetUserDetailAsync(ulong userId)
    {
        await using var conn = await _db.OpenConnectionAsync();

        const string userSql = @"
            SELECT id, username, email, first_name, middle_name, last_name, contact_number, is_active,
                   CASE WHEN lockout_until IS NOT NULL AND lockout_until > NOW() THEN 1 ELSE 0 END AS is_locked
            FROM users
            WHERE id = @id
            LIMIT 1;";

        AdminUserDetail? detail = null;
        await using (var cmd = new MySqlCommand(userSql, conn))
        {
            cmd.Parameters.AddWithValue("@id", userId);
            await using var reader = await cmd.ExecuteReaderAsync();
            if (await reader.ReadAsync())
            {
                detail = new AdminUserDetail
                {
                    Id = reader.GetUInt64("id"),
                    Username = reader.GetString("username"),
                    Email = reader.GetString("email"),
                    FirstName = reader.GetString("first_name"),
                    MiddleName = reader.IsDBNull("middle_name") ? null : reader.GetString("middle_name"),
                    LastName = reader.GetString("last_name"),
                    ContactNumber = reader.IsDBNull("contact_number") ? null : reader.GetString("contact_number"),
                    IsActive = reader.GetBoolean("is_active"),
                    IsLockedOut = reader.GetInt32("is_locked") == 1
                };
            }
        }

        if (detail == null)
        {
            return null;
        }

        const string roleSql = "SELECT role_id FROM user_roles WHERE user_id = @id;";
        await using (var cmd = new MySqlCommand(roleSql, conn))
        {
            cmd.Parameters.AddWithValue("@id", userId);
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                detail.RoleIds.Add(reader.GetByte("role_id"));
            }
        }

        return detail;
    }

    /// <summary>
    /// Creates a new user account with a temporary hashed password and assigns one or more roles.
    /// </summary>
    public async Task<ServiceResult> CreateUserAsync(
        string username,
        string email,
        string tempPassword,
        string firstName,
        string? middleName,
        string lastName,
        string? contactNumber,
        List<byte> roleIds,
        ulong adminUserId,
        string? ipAddress)
    {
        username = username.Trim();
        email = email.Trim();
        firstName = firstName.Trim();
        lastName = lastName.Trim();

        if (roleIds.Count == 0)
        {
            return new ServiceResult { Success = false, Message = "Select at least one role." };
        }

        if (tempPassword.Length < 8)
        {
            return new ServiceResult { Success = false, Message = "Temporary password must be at least 8 characters." };
        }

        await using var conn = await _db.OpenConnectionAsync();

        // Check duplicate username or email
        const string existsSql = "SELECT COUNT(*) FROM users WHERE username = @username OR email = @email;";
        await using (var checkCmd = new MySqlCommand(existsSql, conn))
        {
            checkCmd.Parameters.AddWithValue("@username", username);
            checkCmd.Parameters.AddWithValue("@email", email);
            long existing = Convert.ToInt64(await checkCmd.ExecuteScalarAsync());
            if (existing > 0)
            {
                return new ServiceResult { Success = false, Message = "Username or email is already in use." };
            }
        }

        var tempAccount = new UserAccount { Username = username, Email = email };
        string passwordHash = _hasher.HashPassword(tempAccount, tempPassword);

        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            const string insertUserSql = @"
                INSERT INTO users (username, email, password_hash, first_name, middle_name, last_name, contact_number, is_active, must_change_password)
                VALUES (@username, @email, @hash, @firstName, @middleName, @lastName, @contact, 1, 1);
                SELECT LAST_INSERT_ID();";

            ulong newUserId;
            await using (var insertCmd = new MySqlCommand(insertUserSql, conn, tx))
            {
                insertCmd.Parameters.AddWithValue("@username", username);
                insertCmd.Parameters.AddWithValue("@email", email);
                insertCmd.Parameters.AddWithValue("@hash", passwordHash);
                insertCmd.Parameters.AddWithValue("@firstName", firstName);
                insertCmd.Parameters.AddWithValue("@middleName", string.IsNullOrWhiteSpace(middleName) ? DBNull.Value : middleName.Trim());
                insertCmd.Parameters.AddWithValue("@lastName", lastName);
                insertCmd.Parameters.AddWithValue("@contact", string.IsNullOrWhiteSpace(contactNumber) ? DBNull.Value : contactNumber.Trim());
                newUserId = Convert.ToUInt64(await insertCmd.ExecuteScalarAsync());
            }

            var addedRoles = new List<byte>();
            foreach (byte roleId in roleIds)
            {
                if (addedRoles.Contains(roleId)) continue;
                addedRoles.Add(roleId);

                const string roleInsertSql = "INSERT INTO user_roles (user_id, role_id, assigned_by) VALUES (@uid, @rid, @adminId);";
                await using var roleCmd = new MySqlCommand(roleInsertSql, conn, tx);
                roleCmd.Parameters.AddWithValue("@uid", newUserId);
                roleCmd.Parameters.AddWithValue("@rid", roleId);
                roleCmd.Parameters.AddWithValue("@adminId", adminUserId);
                await roleCmd.ExecuteNonQueryAsync();
            }

            await WriteAuditInternalAsync(conn, tx, adminUserId, "USER_CREATED", "users", newUserId.ToString(), $"Created {username}", ipAddress);
            await tx.CommitAsync();

            return new ServiceResult { Success = true, Message = $"Account '{username}' created." };
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    /// <summary>
    /// Updates a user's profile fields, active status, and assigned roles.
    /// </summary>
    public async Task<ServiceResult> UpdateUserAsync(
        AdminUserDetail input,
        ulong adminUserId,
        string? ipAddress)
    {
        if (input.RoleIds.Count == 0)
        {
            return new ServiceResult { Success = false, Message = "User must have at least one role." };
        }

        if (input.Id == adminUserId && !input.IsActive)
        {
            return new ServiceResult { Success = false, Message = "You cannot deactivate your own account." };
        }

        await using var conn = await _db.OpenConnectionAsync();

        const string dupSql = "SELECT COUNT(*) FROM users WHERE email = @email AND id <> @id;";
        await using (var dupCmd = new MySqlCommand(dupSql, conn))
        {
            dupCmd.Parameters.AddWithValue("@email", input.Email.Trim());
            dupCmd.Parameters.AddWithValue("@id", input.Id);
            if (Convert.ToInt64(await dupCmd.ExecuteScalarAsync()) > 0)
            {
                return new ServiceResult { Success = false, Message = "Another user already uses that email." };
            }
        }

        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            const string updateSql = @"
                UPDATE users
                SET email = @email,
                    first_name = @firstName,
                    middle_name = @middleName,
                    last_name = @lastName,
                    contact_number = @contact,
                    is_active = @isActive
                WHERE id = @id;";

            await using (var cmd = new MySqlCommand(updateSql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@email", input.Email.Trim());
                cmd.Parameters.AddWithValue("@firstName", input.FirstName.Trim());
                cmd.Parameters.AddWithValue("@middleName", string.IsNullOrWhiteSpace(input.MiddleName) ? DBNull.Value : input.MiddleName.Trim());
                cmd.Parameters.AddWithValue("@lastName", input.LastName.Trim());
                cmd.Parameters.AddWithValue("@contact", string.IsNullOrWhiteSpace(input.ContactNumber) ? DBNull.Value : input.ContactNumber.Trim());
                cmd.Parameters.AddWithValue("@isActive", input.IsActive ? 1 : 0);
                cmd.Parameters.AddWithValue("@id", input.Id);
                await cmd.ExecuteNonQueryAsync();
            }

            const string deleteRolesSql = "DELETE FROM user_roles WHERE user_id = @id;";
            await using (var delCmd = new MySqlCommand(deleteRolesSql, conn, tx))
            {
                delCmd.Parameters.AddWithValue("@id", input.Id);
                await delCmd.ExecuteNonQueryAsync();
            }

            var addedRoles = new List<byte>();
            foreach (byte roleId in input.RoleIds)
            {
                if (addedRoles.Contains(roleId)) continue;
                addedRoles.Add(roleId);

                const string insSql = "INSERT INTO user_roles (user_id, role_id, assigned_by) VALUES (@uid, @rid, @adminId);";
                await using var insCmd = new MySqlCommand(insSql, conn, tx);
                insCmd.Parameters.AddWithValue("@uid", input.Id);
                insCmd.Parameters.AddWithValue("@rid", roleId);
                insCmd.Parameters.AddWithValue("@adminId", adminUserId);
                await insCmd.ExecuteNonQueryAsync();
            }

            await WriteAuditInternalAsync(conn, tx, adminUserId, "USER_UPDATED", "users", input.Id.ToString(), $"Updated roles/profile (Active={input.IsActive})", ipAddress);
            await tx.CommitAsync();

            return new ServiceResult { Success = true, Message = "User updated." };
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    /// <summary>
    /// Clears failed login counters and lockout expiration for a user.
    /// </summary>
    public async Task<ServiceResult> UnlockUserAsync(ulong userId, ulong adminUserId, string? ipAddress)
    {
        await using var conn = await _db.OpenConnectionAsync();
        const string sql = "UPDATE users SET failed_login_attempts = 0, lockout_until = NULL WHERE id = @id;";
        await using (var cmd = new MySqlCommand(sql, conn))
        {
            cmd.Parameters.AddWithValue("@id", userId);
            await cmd.ExecuteNonQueryAsync();
        }

        await WriteAuditInternalAsync(conn, null, adminUserId, "USER_UNLOCKED", "users", userId.ToString(), "Cleared lockout", ipAddress);
        return new ServiceResult { Success = true, Message = "Account unlocked." };
    }

    /// <summary>
    /// Resets a user's password to a temporary password and forces change on next login.
    /// </summary>
    public async Task<ServiceResult> ResetPasswordAsync(ulong userId, string newTempPassword, ulong adminUserId, string? ipAddress)
    {
        if (string.IsNullOrWhiteSpace(newTempPassword) || newTempPassword.Length < 8)
        {
            return new ServiceResult { Success = false, Message = "Temporary password must be at least 8 characters." };
        }

        await using var conn = await _db.OpenConnectionAsync();
        var user = new UserAccount { Id = userId };
        string hash = _hasher.HashPassword(user, newTempPassword);

        const string sql = "UPDATE users SET password_hash = @hash, must_change_password = 1, failed_login_attempts = 0, lockout_until = NULL WHERE id = @id;";
        await using (var cmd = new MySqlCommand(sql, conn))
        {
            cmd.Parameters.AddWithValue("@hash", hash);
            cmd.Parameters.AddWithValue("@id", userId);
            await cmd.ExecuteNonQueryAsync();
        }

        await WriteAuditInternalAsync(conn, null, adminUserId, "PASSWORD_RESET_BY_ADMIN", "users", userId.ToString(), "Admin issued temporary password", ipAddress);
        return new ServiceResult { Success = true, Message = "Temporary password set." };
    }

    /// <summary>
    /// Returns all entries in `system_settings`.
    /// </summary>
    public async Task<List<SystemSettingItem>> GetSystemSettingsAsync()
    {
        var items = new List<SystemSettingItem>();
        await using var conn = await _db.OpenConnectionAsync();

        const string sql = "SELECT setting_key, setting_value, COALESCE(description, '') AS description FROM system_settings ORDER BY setting_key;";
        await using var cmd = new MySqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(new SystemSettingItem
            {
                Key = reader.GetString("setting_key"),
                Value = reader.GetString("setting_value"),
                Description = reader.GetString("description")
            });
        }

        return items;
    }

    /// <summary>
    /// Updates multiple system settings in one transaction and logs the change.
    /// </summary>
    public async Task<ServiceResult> SaveSettingsAsync(Dictionary<string, string> settings, ulong adminUserId, string? ipAddress)
    {
        await using var conn = await _db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            const string sql = "UPDATE system_settings SET setting_value = @val, updated_by = @adminId WHERE setting_key = @key;";
            foreach (var entry in settings)
            {
                if (string.IsNullOrWhiteSpace(entry.Value))
                {
                    await tx.RollbackAsync();
                    return new ServiceResult { Success = false, Message = "All settings must have a value." };
                }

                await using var cmd = new MySqlCommand(sql, conn, tx);
                cmd.Parameters.AddWithValue("@val", entry.Value.Trim());
                cmd.Parameters.AddWithValue("@adminId", adminUserId);
                cmd.Parameters.AddWithValue("@key", entry.Key);
                await cmd.ExecuteNonQueryAsync();
            }

            await WriteAuditInternalAsync(conn, tx, adminUserId, "SETTINGS_UPDATED", "system_settings", null, "Updated general system settings", ipAddress);
            await tx.CommitAsync();
            return new ServiceResult { Success = true, Message = "Settings saved." };
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    /// <summary>
    /// Lists all academic terms ordered from newest to oldest.
    /// </summary>
    public async Task<List<AcademicTermRow>> GetAcademicTermsAsync()
    {
        var terms = new List<AcademicTermRow>();
        await using var conn = await _db.OpenConnectionAsync();

        const string sql = @"
            SELECT id, school_year, semester, start_date, end_date, enrollment_start, enrollment_end, default_max_units, is_current, status
            FROM academic_terms
            ORDER BY school_year DESC, FIELD(semester, 'Summer', '2nd Semester', '1st Semester');";

        await using var cmd = new MySqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            terms.Add(new AcademicTermRow
            {
                Id = reader.GetUInt32("id"),
                SchoolYear = reader.GetString("school_year"),
                Semester = reader.GetString("semester"),
                StartDate = reader.GetDateTime("start_date"),
                EndDate = reader.GetDateTime("end_date"),
                EnrollmentStart = reader.GetDateTime("enrollment_start"),
                EnrollmentEnd = reader.GetDateTime("enrollment_end"),
                DefaultMaxUnits = reader.GetDecimal("default_max_units"),
                IsCurrent = reader.GetBoolean("is_current"),
                Status = reader.GetString("status")
            });
        }

        return terms;
    }

    /// <summary>
    /// Creates a new academic term after validating date ranges and duplicates.
    /// </summary>
    public async Task<ServiceResult> CreateAcademicTermAsync(
        string schoolYear,
        string semester,
        DateTime startDate,
        DateTime endDate,
        DateTime enrollmentStart,
        DateTime enrollmentEnd,
        decimal defaultMaxUnits,
        ulong adminUserId,
        string? ipAddress)
    {
        schoolYear = schoolYear.Trim();
        if (startDate >= endDate || enrollmentStart >= enrollmentEnd)
        {
            return new ServiceResult { Success = false, Message = "Start dates must be earlier than end dates." };
        }

        await using var conn = await _db.OpenConnectionAsync();

        const string dupSql = "SELECT COUNT(*) FROM academic_terms WHERE school_year = @sy AND semester = @sem;";
        await using (var dupCmd = new MySqlCommand(dupSql, conn))
        {
            dupCmd.Parameters.AddWithValue("@sy", schoolYear);
            dupCmd.Parameters.AddWithValue("@sem", semester);
            if (Convert.ToInt64(await dupCmd.ExecuteScalarAsync()) > 0)
            {
                return new ServiceResult { Success = false, Message = "That school year and semester already exists." };
            }
        }

        const string insertSql = @"
            INSERT INTO academic_terms (school_year, semester, start_date, end_date, enrollment_start, enrollment_end, default_max_units, is_current, status)
            VALUES (@sy, @sem, @start, @end, @enrStart, @enrEnd, @maxUnits, 0, 'Upcoming');";

        await using (var cmd = new MySqlCommand(insertSql, conn))
        {
            cmd.Parameters.AddWithValue("@sy", schoolYear);
            cmd.Parameters.AddWithValue("@sem", semester);
            cmd.Parameters.AddWithValue("@start", startDate.Date);
            cmd.Parameters.AddWithValue("@end", endDate.Date);
            cmd.Parameters.AddWithValue("@enrStart", enrollmentStart);
            cmd.Parameters.AddWithValue("@enrEnd", enrollmentEnd);
            cmd.Parameters.AddWithValue("@maxUnits", defaultMaxUnits);
            await cmd.ExecuteNonQueryAsync();
        }

        await WriteAuditInternalAsync(conn, null, adminUserId, "TERM_CREATED", "academic_terms", null, $"{schoolYear} {semester}", ipAddress);
        return new ServiceResult { Success = true, Message = $"Added {schoolYear} ({semester})." };
    }

    /// <summary>
    /// Marks one term as the current active academic term and updates its status.
    /// </summary>
    public async Task<ServiceResult> UpdateTermAsync(uint termId, string status, bool setCurrent, ulong adminUserId, string? ipAddress)
    {
        await using var conn = await _db.OpenConnectionAsync();
        await using var tx = await conn.BeginTransactionAsync();
        try
        {
            if (setCurrent)
            {
                await using var clearCmd = new MySqlCommand("UPDATE academic_terms SET is_current = 0;", conn, tx);
                await clearCmd.ExecuteNonQueryAsync();
            }

            const string sql = @"
                UPDATE academic_terms
                SET status = @status,
                    is_current = CASE WHEN @setCurrent = 1 THEN 1 ELSE is_current END
                WHERE id = @id;";

            await using (var cmd = new MySqlCommand(sql, conn, tx))
            {
                cmd.Parameters.AddWithValue("@status", status);
                cmd.Parameters.AddWithValue("@setCurrent", setCurrent ? 1 : 0);
                cmd.Parameters.AddWithValue("@id", termId);
                await cmd.ExecuteNonQueryAsync();
            }

            await WriteAuditInternalAsync(conn, tx, adminUserId, "TERM_UPDATED", "academic_terms", termId.ToString(), $"Status={status}, Current={setCurrent}", ipAddress);
            await tx.CommitAsync();

            return new ServiceResult { Success = true, Message = "Academic term updated." };
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }

    /// <summary>
    /// Searches recent entries in `audit_logs`.
    /// </summary>
    public async Task<List<AdminAuditLogRow>> GetAuditLogsAsync(string? search, string? actionFilter)
    {
        var logs = new List<AdminAuditLogRow>();
        await using var conn = await _db.OpenConnectionAsync();

        const string sql = @"
            SELECT al.id, COALESCE(u.username, 'System') AS username, al.action, al.entity_name,
                   COALESCE(al.entity_id, '') AS entity_id,
                   COALESCE(al.details, '') AS details,
                   COALESCE(al.ip_address, '') AS ip_address,
                   al.created_at
            FROM audit_logs al
            LEFT JOIN users u ON u.id = al.user_id
            WHERE (@search = '' OR COALESCE(u.username, 'System') LIKE @pattern OR COALESCE(al.details, '') LIKE @pattern)
              AND (@action = '' OR al.action = @action)
            ORDER BY al.created_at DESC
            LIMIT 100;";

        string cleanSearch = (search ?? "").Trim();
        string cleanAction = (actionFilter ?? "").Trim();

        await using var cmd = new MySqlCommand(sql, conn);
        cmd.Parameters.AddWithValue("@search", cleanSearch);
        cmd.Parameters.AddWithValue("@pattern", "%" + cleanSearch + "%");
        cmd.Parameters.AddWithValue("@action", cleanAction);

        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            logs.Add(new AdminAuditLogRow
            {
                Id = reader.GetUInt64("id"),
                Username = reader.GetString("username"),
                Action = reader.GetString("action"),
                EntityName = reader.GetString("entity_name"),
                EntityId = reader.GetString("entity_id"),
                Details = reader.GetString("details"),
                IpAddress = reader.GetString("ip_address"),
                CreatedAt = reader.GetDateTime("created_at")
            });
        }

        return logs;
    }

    /// <summary>
    /// Lists distinct action types recorded in `audit_logs` for filtering.
    /// </summary>
    public async Task<List<string>> GetDistinctAuditActionsAsync()
    {
        var actions = new List<string>();
        await using var conn = await _db.OpenConnectionAsync();

        const string sql = "SELECT DISTINCT action FROM audit_logs ORDER BY action;";
        await using var cmd = new MySqlCommand(sql, conn);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            actions.Add(reader.GetString("action"));
        }

        return actions;
    }

    private static async Task WriteAuditInternalAsync(
        MySqlConnection conn,
        MySqlTransaction? tx,
        ulong adminUserId,
        string action,
        string entity,
        string? entityId,
        string details,
        string? ipAddress)
    {
        const string sql = @"
            INSERT INTO audit_logs (user_id, action, entity_name, entity_id, details, ip_address)
            VALUES (@uid, @action, @entity, @eid, @details, @ip);";

        await using var cmd = new MySqlCommand(sql, conn, tx);
        cmd.Parameters.AddWithValue("@uid", adminUserId);
        cmd.Parameters.AddWithValue("@action", action);
        cmd.Parameters.AddWithValue("@entity", entity);
        cmd.Parameters.AddWithValue("@eid", (object?)entityId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@details", details);
        cmd.Parameters.AddWithValue("@ip", (object?)ipAddress ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync();
    }
}
