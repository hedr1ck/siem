using System.Security.Claims;

namespace siem.Models;

/// <summary>
/// Role codes matching the `roles.code` column in MySQL.
/// </summary>
public static class RoleCodes
{
    public const string SysAdmin = "SYS_ADMIN";
    public const string Registrar = "REGISTRAR";
    public const string Admission = "ADMISSION";
    public const string Faculty = "FACULTY";
    public const string Student = "STUDENT";
    public const string DeptChair = "DEPT_CHAIR";
}

/// <summary>
/// Represents a user row from the `users` table.
/// </summary>
public class UserAccount
{
    public ulong Id { get; set; }
    public string Username { get; set; } = "";
    public string Email { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string? MiddleName { get; set; }
    public string LastName { get; set; } = "";
    public bool IsActive { get; set; }
    public bool MustChangePassword { get; set; }
    public byte FailedLoginAttempts { get; set; }
    public DateTime? LockoutUntil { get; set; }

    public string FullName
    {
        get
        {
            if (string.IsNullOrWhiteSpace(MiddleName))
            {
                return FirstName + " " + LastName;
            }
            return FirstName + " " + MiddleName + " " + LastName;
        }
    }
}

/// <summary>
/// Result returned after attempting to sign in.
/// </summary>
public class LoginResult
{
    public bool Success { get; set; }
    public bool MustChangePassword { get; set; }
    public string ErrorMessage { get; set; } = "";
    public ClaimsPrincipal? UserPrincipal { get; set; }
}

/// <summary>
/// Result returned after updating a user's password.
/// </summary>
public class PasswordChangeResult
{
    public bool Success { get; set; }
    public string ErrorMessage { get; set; } = "";
}
