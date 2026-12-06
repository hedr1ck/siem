namespace siem.Models;

/// <summary>
/// Represents a system role from the `roles` table.
/// </summary>
public class RoleOption
{
    public byte Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}

/// <summary>
/// Summary row shown in the System Administrator user management table.
/// </summary>
public class AdminUserRow
{
    public ulong Id { get; set; }
    public string Username { get; set; } = "";
    public string Email { get; set; } = "";
    public string FullName { get; set; } = "";
    public bool IsActive { get; set; }
    public bool IsLockedOut { get; set; }
    public bool MustChangePassword { get; set; }
    public DateTime? LastLoginAt { get; set; }
    public string RoleNames { get; set; } = "";
    public string RoleCodesCsv { get; set; } = "";
}

/// <summary>
/// Editable user details and assigned role IDs.
/// </summary>
public class AdminUserDetail
{
    public ulong Id { get; set; }
    public string Username { get; set; } = "";
    public string Email { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string? MiddleName { get; set; }
    public string LastName { get; set; } = "";
    public string? ContactNumber { get; set; }
    public bool IsActive { get; set; }
    public bool IsLockedOut { get; set; }
    public List<byte> RoleIds { get; set; } = new List<byte>();
}

/// <summary>
/// Represents a configurable key-value entry in `system_settings`.
/// </summary>
public class SystemSettingItem
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public string Description { get; set; } = "";
}

/// <summary>
/// Represents a semester / academic term in `academic_terms`.
/// </summary>
public class AcademicTermRow
{
    public uint Id { get; set; }
    public string SchoolYear { get; set; } = "";
    public string Semester { get; set; } = "";
    public DateTime StartDate { get; set; }
    public DateTime EndDate { get; set; }
    public DateTime EnrollmentStart { get; set; }
    public DateTime EnrollmentEnd { get; set; }
    public decimal DefaultMaxUnits { get; set; }
    public bool IsCurrent { get; set; }
    public string Status { get; set; } = "";
}

/// <summary>
/// Audit log row for `/Admin/AuditLogs`.
/// </summary>
public class AdminAuditLogRow
{
    public ulong Id { get; set; }
    public string Username { get; set; } = "System";
    public string Action { get; set; } = "";
    public string EntityName { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Details { get; set; } = "";
    public string IpAddress { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// Standard operation result for Admin actions.
/// </summary>
public class ServiceResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
}
