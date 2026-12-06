namespace siem.Models;

/// <summary>
/// Holds all data displayed on the main dashboard page.
/// </summary>
public class DashboardData
{
    public string InstitutionName { get; set; } = "SIEM";
    public TermInfo? CurrentTerm { get; set; }
    public int TotalStudents { get; set; }
    public int CurrentEnrollments { get; set; }
    public int OpenOfferingsCount { get; set; }
    public int PendingDocuments { get; set; }
    public int PendingGrades { get; set; }

    public StudentInfo? Student { get; set; }
    public List<OfferingRow> Offerings { get; set; } = new List<OfferingRow>();
    public List<FacultyRow> FacultyClasses { get; set; } = new List<FacultyRow>();
    public List<StandingRow> DepartmentStandings { get; set; } = new List<StandingRow>();
    public List<AuditRow> AuditLogs { get; set; } = new List<AuditRow>();
}

/// <summary>
/// Active academic term details.
/// </summary>
public class TermInfo
{
    public uint Id { get; set; }
    public string SchoolYear { get; set; } = "";
    public string Semester { get; set; } = "";
    public string Status { get; set; } = "";
}

/// <summary>
/// Student profile, GWA, and enrolled subjects for the current term.
/// </summary>
public class StudentInfo
{
    public string StudentNumber { get; set; } = "";
    public string ProgramCode { get; set; } = "";
    public string ProgramName { get; set; } = "";
    public string CurriculumCode { get; set; } = "";
    public byte YearLevel { get; set; }
    public string Classification { get; set; } = "";
    public string AcademicStanding { get; set; } = "";
    public decimal TotalUnitsEarned { get; set; }
    public decimal? CumulativeGwa { get; set; }
    public decimal CurrentUnits { get; set; }
    public string EnrollmentStatus { get; set; } = "Not Enrolled";
    public List<SubjectRow> Subjects { get; set; } = new List<SubjectRow>();
}

/// <summary>
/// A subject enrolled by a student.
/// </summary>
public class SubjectRow
{
    public string SubjectCode { get; set; } = "";
    public string SubjectTitle { get; set; } = "";
    public string SectionCode { get; set; } = "";
    public decimal Units { get; set; }
    public string Schedule { get; set; } = "";
}

/// <summary>
/// A subject offering row from `vw_offering_availability`.
/// </summary>
public class OfferingRow
{
    public string SubjectCode { get; set; } = "";
    public string SubjectTitle { get; set; } = "";
    public string SectionCode { get; set; } = "";
    public string InstructorName { get; set; } = "TBA";
    public ushort EnrolledCount { get; set; }
    public ushort MaxCapacity { get; set; }
    public string Status { get; set; } = "";
    public string Schedule { get; set; } = "TBA";
}

/// <summary>
/// A class taught by a faculty member.
/// </summary>
public class FacultyRow
{
    public string SubjectCode { get; set; } = "";
    public string SubjectTitle { get; set; } = "";
    public string SectionCode { get; set; } = "";
    public ushort EnrolledCount { get; set; }
    public ushort MaxCapacity { get; set; }
    public string Schedule { get; set; } = "TBA";
}

/// <summary>
/// Student count grouped by program and academic standing.
/// </summary>
public class StandingRow
{
    public string ProgramCode { get; set; } = "";
    public string Standing { get; set; } = "";
    public int Count { get; set; }
}

/// <summary>
/// Recent security or audit event row.
/// </summary>
public class AuditRow
{
    public string Username { get; set; } = "System";
    public string Action { get; set; } = "";
    public string Details { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}
