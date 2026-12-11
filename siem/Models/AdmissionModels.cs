namespace siem.Models;

/// <summary>
/// Summary row shown in the Admission Student Directory.
/// </summary>
public class AdmissionStudentRow
{
    public ulong StudentId { get; set; }
    public string StudentNumber { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string ProgramCode { get; set; } = "";
    public string CurriculumCode { get; set; } = "";
    public byte YearLevel { get; set; }
    public string Classification { get; set; } = "";
    public string AcademicStanding { get; set; } = "";
    public int TotalDocuments { get; set; }
    public int VerifiedDocuments { get; set; }
    public int PendingDocuments { get; set; }
    public DateTime AdmissionDate { get; set; }
}

/// <summary>
/// Academic program and curriculum dropdown option for Admission forms.
/// </summary>
public class AdmissionCurriculumOption
{
    public uint CurriculumId { get; set; }
    public uint ProgramId { get; set; }
    public string ProgramCode { get; set; } = "";
    public string ProgramName { get; set; } = "";
    public string CurriculumCode { get; set; } = "";
    public bool IsActive { get; set; }
}

/// <summary>
/// Full student profile data edited on `/Admission/StudentDetails`.
/// </summary>
public class AdmissionStudentDetail
{
    public ulong StudentId { get; set; }
    public ulong UserId { get; set; }
    public string StudentNumber { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string? MiddleName { get; set; }
    public string LastName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? ContactNumber { get; set; }
    public uint AcademicProgramId { get; set; }
    public uint CurriculumId { get; set; }
    public byte YearLevel { get; set; }
    public string Classification { get; set; } = "Freshman";
    public string AcademicStanding { get; set; } = "Regular";
    public DateTime DateOfBirth { get; set; }
    public string Sex { get; set; } = "Male";
    public string CivilStatus { get; set; } = "Single";
    public string Nationality { get; set; } = "Filipino";
    public string HomeAddress { get; set; } = "";
    public string? GuardianName { get; set; }
    public string? GuardianContact { get; set; }
    public string? PreviousSchool { get; set; }
    public string? PreviousSchoolYear { get; set; }
    public DateTime AdmissionDate { get; set; }
}

/// <summary>
/// Uploaded admission document record from `student_documents`.
/// </summary>
public class StudentDocumentRow
{
    public ulong Id { get; set; }
    public string DocumentType { get; set; } = "";
    public string OriginalFileName { get; set; } = "";
    public string StoredFilePath { get; set; } = "";
    public string MimeType { get; set; } = "";
    public uint FileSizeBytes { get; set; }
    public string VerificationStatus { get; set; } = "Pending";
    public string VerifiedByName { get; set; } = "";
    public DateTime? VerifiedAt { get; set; }
    public string Remarks { get; set; } = "";
    public DateTime UploadedAt { get; set; }
}

/// <summary>
/// Dashboard summary counters for `/Admission/Index`.
/// </summary>
public class AdmissionStats
{
    public int TotalStudents { get; set; }
    public int FreshmenAndTransferees { get; set; }
    public int PendingDocuments { get; set; }
    public int VerifiedDocuments { get; set; }
}

/// <summary>
/// Result returned when registering a new student.
/// </summary>
public class RegisterStudentResult
{
    public bool Success { get; set; }
    public string Message { get; set; } = "";
    public ulong? NewStudentId { get; set; }
}

/// <summary>
/// Holds a student profile together with their uploaded admission documents.
/// </summary>
public class StudentDetailResult
{
    public AdmissionStudentDetail? Student { get; set; }
    public List<StudentDocumentRow> Documents { get; set; } = new List<StudentDocumentRow>();
}

/// <summary>
/// File path and metadata needed to download an admission document safely.
/// </summary>
public class DocumentDownloadInfo
{
    public string FullPath { get; set; } = "";
    public string MimeType { get; set; } = "";
    public string OriginalFileName { get; set; } = "";
}
