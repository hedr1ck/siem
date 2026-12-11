namespace siem.Models;

/// <summary>
/// Profile and current enrollment header for the signed-in student.
/// </summary>
public class StudentPortalProfile
{
    public ulong StudentId { get; set; }
    public string StudentNumber { get; set; } = "";
    public string FullName { get; set; } = "";
    public uint ProgramId { get; set; }
    public string ProgramCode { get; set; } = "";
    public string ProgramName { get; set; } = "";
    public uint CurriculumId { get; set; }
    public string CurriculumCode { get; set; } = "";
    public byte YearLevel { get; set; }
    public string Classification { get; set; } = "";
    public string AcademicStanding { get; set; } = "";
}

/// <summary>
/// Active term and student's current enrollment summary.
/// </summary>
public class StudentEnrollmentSummary
{
    public uint TermId { get; set; }
    public string SchoolYear { get; set; } = "";
    public string Semester { get; set; } = "";
    public string TermStatus { get; set; } = "";
    public bool IsEnrollmentOpen { get; set; }
    public ulong? EnrollmentId { get; set; }
    public string EnrollmentReference { get; set; } = "";
    public string EnrollmentStatus { get; set; } = "Not Enrolled";
    public decimal MaxAllowedUnits { get; set; }
    public decimal TotalEnrolledUnits { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public List<EnrolledSubjectRow> EnrolledSubjects { get; set; } = new List<EnrolledSubjectRow>();
}

/// <summary>
/// A subject currently enrolled by the student in the active term.
/// </summary>
public class EnrolledSubjectRow
{
    public ulong EnrollmentItemId { get; set; }
    public ulong SubjectOfferingId { get; set; }
    public string SubjectCode { get; set; } = "";
    public string SubjectTitle { get; set; } = "";
    public string SectionCode { get; set; } = "";
    public string InstructorName { get; set; } = "TBA";
    public decimal Units { get; set; }
    public string Schedule { get; set; } = "TBA";
    public bool CanDrop { get; set; }
}

/// <summary>
/// Available subject offering for the current term with live eligibility check.
/// </summary>
public class AvailableOfferingRow
{
    public ulong SubjectOfferingId { get; set; }
    public uint SubjectId { get; set; }
    public string SubjectCode { get; set; } = "";
    public string SubjectTitle { get; set; } = "";
    public decimal Units { get; set; }
    public string SectionCode { get; set; } = "";
    public string InstructorName { get; set; } = "TBA";
    public ushort EnrolledCount { get; set; }
    public ushort MaxCapacity { get; set; }
    public int AvailableSlots { get; set; }
    public string Status { get; set; } = "";
    public string Schedule { get; set; } = "TBA";
    public byte RecommendedYearLevel { get; set; }
    public bool IsEligible { get; set; }
    public string EligibilityNote { get; set; } = "Eligible";
}

/// <summary>
/// Internal schedule slot used for time overlap detection.
/// </summary>
public class ScheduleSlot
{
    public ulong SubjectOfferingId { get; set; }
    public string SubjectCode { get; set; } = "";
    public string DayOfWeek { get; set; } = "";
    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
}

/// <summary>
/// Term-grouped grades view model for `/Student/Grades`.
/// </summary>
public class StudentTermGradesGroup
{
    public string SchoolYear { get; set; } = "";
    public string Semester { get; set; } = "";
    public decimal UnitsAttempted { get; set; }
    public decimal UnitsEarned { get; set; }
    public decimal? TermGwa { get; set; }
    public List<StudentGradeRecordRow> Subjects { get; set; } = new List<StudentGradeRecordRow>();
}

/// <summary>
/// Overall academic record data for `/Student/Grades`.
/// </summary>
public class StudentGradesPageData
{
    public StudentPortalProfile Profile { get; set; } = new StudentPortalProfile();
    public decimal TotalUnitsEarned { get; set; }
    public decimal? CumulativeGwa { get; set; }
    public List<StudentTermGradesGroup> Terms { get; set; } = new List<StudentTermGradesGroup>();
}

/// <summary>
/// Curriculum checklist subject row for `/Student/Curriculum`.
/// </summary>
public class CurriculumChecklistRow
{
    public byte RecommendedYearLevel { get; set; }
    public string RecommendedSemester { get; set; } = "";
    public string SubjectCode { get; set; } = "";
    public string SubjectTitle { get; set; } = "";
    public decimal LectureUnits { get; set; }
    public decimal LabUnits { get; set; }
    public decimal TotalUnits { get; set; }
    public bool IsElective { get; set; }
    public string Prerequisites { get; set; } = "None";
    public string CompletionStatus { get; set; } = "Not Taken";
    public string GradeEarned { get; set; } = "-";
}

/// <summary>
/// Holds all data needed by `/Student/Index` (Online Enrollment).
/// </summary>
public class StudentEnrollmentPageData
{
    public StudentPortalProfile? Profile { get; set; }
    public StudentEnrollmentSummary? Enrollment { get; set; }
    public List<AvailableOfferingRow> Offerings { get; set; } = new List<AvailableOfferingRow>();
}

/// <summary>
/// Holds all data needed by `/Student/Curriculum`.
/// </summary>
public class StudentCurriculumPageData
{
    public StudentPortalProfile? Profile { get; set; }
    public List<CurriculumChecklistRow> Checklist { get; set; } = new List<CurriculumChecklistRow>();
}

/// <summary>
/// Simple prerequisite subject pair (ID and code).
/// </summary>
public class PrerequisiteInfo
{
    public uint SubjectId { get; set; }
    public string SubjectCode { get; set; } = "";
}
