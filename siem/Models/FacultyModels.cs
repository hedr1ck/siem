namespace siem.Models;

public class FacultyOfferingItem
{
    public ulong SubjectOfferingId { get; set; }
    public string SubjectCode { get; set; } = string.Empty;
    public string SubjectTitle { get; set; } = string.Empty;
    public string SectionCode { get; set; } = string.Empty;
    public string TermLabel { get; set; } = string.Empty;
    public decimal TotalUnits { get; set; }
    public int EnrolledCount { get; set; }
    public int MaxCapacity { get; set; }
    public string ScheduleSummary { get; set; } = string.Empty;
}

public class FacultyRosterRow
{
    public ulong EnrollmentItemId { get; set; }
    public string StudentNumber { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string ItemStatus { get; set; } = string.Empty;
    public decimal? MidtermPercentage { get; set; }
    public decimal? FinalTermPercentage { get; set; }
    public decimal? ComputedPercentage { get; set; }
    public string FinalGradeCode { get; set; } = string.Empty;
    public string Remarks { get; set; } = "In Progress";
    public string ValidationStatus { get; set; } = "Draft";
}

public class FacultyGradeEntry
{
    public ulong EnrollmentItemId { get; set; }
    public decimal? MidtermPercentage { get; set; }
    public decimal? FinalTermPercentage { get; set; }
    public string FinalGradeCode { get; set; } = string.Empty;
    public string Remarks { get; set; } = string.Empty;
}