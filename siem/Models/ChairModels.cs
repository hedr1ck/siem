namespace siem.Models;

/// <summary>
/// Department assigned to the signed-in Department Chairperson.
/// </summary>
public class ChairDepartmentInfo
{
    public uint Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}

/// <summary>
/// Academic program option under the chairperson's department.
/// </summary>
public class ProgramOption
{
    public uint Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}

/// <summary>
/// Student academic performance summary row for Department Chairperson monitoring.
/// </summary>
public class StudentPerformanceRow
{
    public ulong StudentId { get; set; }
    public string StudentNumber { get; set; } = "";
    public string StudentName { get; set; } = "";
    public string ProgramCode { get; set; } = "";
    public string CurriculumCode { get; set; } = "";
    public byte YearLevel { get; set; }
    public string Classification { get; set; } = "";
    public string AcademicStanding { get; set; } = "";
    public decimal UnitsEarned { get; set; }
    public decimal? CumulativeGwa { get; set; }
    public int FailedCount { get; set; }
    public int IncCount { get; set; }
}

/// <summary>
/// Pass/fail/incomplete summary per subject under the chairperson's department.
/// </summary>
public class SubjectPerformanceRow
{
    public string SubjectCode { get; set; } = "";
    public string SubjectTitle { get; set; } = "";
    public int TotalGraded { get; set; }
    public int PassedCount { get; set; }
    public int FailedCount { get; set; }
    public int IncCount { get; set; }
    public decimal? AverageGradePoint { get; set; }
}

/// <summary>
/// Detailed student profile header on `/Chair/StudentGrades`.
/// </summary>
public class ChairStudentHeader
{
    public ulong StudentId { get; set; }
    public string StudentNumber { get; set; } = "";
    public string FullName { get; set; } = "";
    public string ProgramCode { get; set; } = "";
    public string ProgramName { get; set; } = "";
    public string CurriculumCode { get; set; } = "";
    public byte YearLevel { get; set; }
    public string Classification { get; set; } = "";
    public string AcademicStanding { get; set; } = "";
    public decimal? CumulativeGwa { get; set; }
    public decimal UnitsEarned { get; set; }
}

/// <summary>
/// Individual subject grade row for `/Chair/StudentGrades`.
/// </summary>
public class StudentGradeRecordRow
{
    public string SchoolYear { get; set; } = "";
    public string Semester { get; set; } = "";
    public string SubjectCode { get; set; } = "";
    public string SubjectTitle { get; set; } = "";
    public decimal Units { get; set; }
    public string FinalGradeCode { get; set; } = "-";
    public string Remarks { get; set; } = "In Progress";
    public string ValidationStatus { get; set; } = "Draft";
}

/// <summary>
/// Holds a student's header profile and full list of grade records.
/// </summary>
public class ChairStudentGradesResult
{
    public ChairStudentHeader? Header { get; set; }
    public List<StudentGradeRecordRow> Grades { get; set; } = new List<StudentGradeRecordRow>();
}

/// <summary>
/// Current term offering row belonging to the chairperson's department.
/// </summary>
public class ChairOfferingRow
{
    public string ProgramCode { get; set; } = "";
    public string SubjectCode { get; set; } = "";
    public string SubjectTitle { get; set; } = "";
    public string SectionCode { get; set; } = "";
    public string InstructorName { get; set; } = "TBA";
    public ushort EnrolledCount { get; set; }
    public ushort MaxCapacity { get; set; }
    public string Status { get; set; } = "";
    public string Schedule { get; set; } = "TBA";
}
