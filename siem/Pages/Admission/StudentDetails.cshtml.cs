using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Models;
using siem.Services;

namespace siem.Pages.Admission;

[Authorize(Policy = "AdmissionAccess")]
public class StudentDetailsModel : PageModel
{
    private readonly AdmissionService _admissionService;

    public StudentDetailsModel(AdmissionService admissionService)
    {
        _admissionService = admissionService;
    }

    [BindProperty]
    public ProfileEditInput Input { get; set; } = new ProfileEditInput();

    public List<AdmissionCurriculumOption> Curricula { get; set; } = new List<AdmissionCurriculumOption>();
    public List<StudentDocumentRow> Documents { get; set; } = new List<StudentDocumentRow>();
    public int MaxUploadMb { get; set; } = 5;

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(ulong id)
    {
        return await LoadStudentAsync(id);
    }

    public async Task<IActionResult> OnPostUpdateProfileAsync()
    {
        if (!ModelState.IsValid)
        {
            await LoadSupportDataAsync(Input.StudentId);
            return Page();
        }

        ulong officerId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        string? ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        var result = await _admissionService.UpdateStudentProfileAsync(new AdmissionStudentDetail
        {
            StudentId = Input.StudentId,
            UserId = Input.UserId,
            StudentNumber = Input.StudentNumber,
            FirstName = Input.FirstName,
            MiddleName = Input.MiddleName,
            LastName = Input.LastName,
            Email = Input.Email,
            ContactNumber = Input.ContactNumber,
            CurriculumId = Input.CurriculumId,
            YearLevel = Input.YearLevel,
            Classification = Input.Classification,
            AcademicStanding = Input.AcademicStanding,
            DateOfBirth = Input.DateOfBirth,
            Sex = Input.Sex,
            CivilStatus = Input.CivilStatus,
            Nationality = Input.Nationality,
            HomeAddress = Input.HomeAddress,
            GuardianName = Input.GuardianName,
            GuardianContact = Input.GuardianContact,
            PreviousSchool = Input.PreviousSchool,
            PreviousSchoolYear = Input.PreviousSchoolYear
        }, officerId, ip);

        if (result.Success) StatusMessage = result.Message;
        else ErrorMessage = result.Message;

        return RedirectToPage(new { id = Input.StudentId });
    }

    public async Task<IActionResult> OnPostUploadDocumentAsync(ulong id, string documentType, IFormFile? uploadFile)
    {
        ulong officerId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        string? ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        var result = await _admissionService.UploadDocumentAsync(id, documentType, uploadFile, officerId, ip);
        if (result.Success) StatusMessage = result.Message;
        else ErrorMessage = result.Message;

        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostVerifyDocumentAsync(ulong id, ulong documentId, string status, string? remarks)
    {
        ulong officerId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        string? ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        var result = await _admissionService.VerifyDocumentAsync(documentId, id, status, remarks, officerId, ip);
        if (result.Success) StatusMessage = result.Message;
        else ErrorMessage = result.Message;

        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnGetDownloadDocumentAsync(ulong id, ulong documentId)
    {
        var doc = await _admissionService.GetDocumentForDownloadAsync(documentId, id);
        if (doc == null)
        {
            return NotFound();
        }

        return PhysicalFile(doc.FullPath, doc.MimeType, doc.OriginalFileName);
    }

    private async Task<IActionResult> LoadStudentAsync(ulong studentId)
    {
        var result = await _admissionService.GetStudentDetailAsync(studentId);
        if (result.Student == null)
        {
            return NotFound();
        }

        var student = result.Student;
        var docs = result.Documents;

        Input = new ProfileEditInput
        {
            StudentId = student.StudentId,
            UserId = student.UserId,
            StudentNumber = student.StudentNumber,
            FirstName = student.FirstName,
            MiddleName = student.MiddleName,
            LastName = student.LastName,
            Email = student.Email,
            ContactNumber = student.ContactNumber,
            CurriculumId = student.CurriculumId,
            YearLevel = student.YearLevel,
            Classification = student.Classification,
            AcademicStanding = student.AcademicStanding,
            DateOfBirth = student.DateOfBirth,
            Sex = student.Sex,
            CivilStatus = student.CivilStatus,
            Nationality = student.Nationality,
            HomeAddress = student.HomeAddress,
            GuardianName = student.GuardianName,
            GuardianContact = student.GuardianContact,
            PreviousSchool = student.PreviousSchool,
            PreviousSchoolYear = student.PreviousSchoolYear
        };

        Documents = docs;
        Curricula = await _admissionService.GetCurriculumOptionsAsync(activeOnly: false);
        MaxUploadMb = await _admissionService.GetMaxUploadSizeMbAsync();
        return Page();
    }

    private async Task LoadSupportDataAsync(ulong studentId)
    {
        var result = await _admissionService.GetStudentDetailAsync(studentId);
        Documents = result.Documents;
        Curricula = await _admissionService.GetCurriculumOptionsAsync(activeOnly: false);
        MaxUploadMb = await _admissionService.GetMaxUploadSizeMbAsync();
    }

    public class ProfileEditInput
    {
        public ulong StudentId { get; set; }
        public ulong UserId { get; set; }
        public string StudentNumber { get; set; } = "";

        [Required]
        [Display(Name = "First Name")]
        public string FirstName { get; set; } = "";

        [Display(Name = "Middle Name")]
        public string? MiddleName { get; set; }

        [Required]
        [Display(Name = "Last Name")]
        public string LastName { get; set; } = "";

        [Required]
        [EmailAddress]
        public string Email { get; set; } = "";

        [Display(Name = "Contact Number")]
        public string? ContactNumber { get; set; }

        [Required]
        [Display(Name = "Program & Curriculum")]
        public uint CurriculumId { get; set; }

        [Range(1, 6)]
        [Display(Name = "Year Level")]
        public byte YearLevel { get; set; } = 1;

        [Required]
        public string Classification { get; set; } = "Freshman";

        [Required]
        [Display(Name = "Academic Standing")]
        public string AcademicStanding { get; set; } = "Regular";

        [Required]
        [DataType(DataType.Date)]
        [Display(Name = "Date of Birth")]
        public DateTime DateOfBirth { get; set; }

        [Required]
        public string Sex { get; set; } = "Male";

        [Required]
        [Display(Name = "Civil Status")]
        public string CivilStatus { get; set; } = "Single";

        [Required]
        public string Nationality { get; set; } = "Filipino";

        [Required]
        [Display(Name = "Home Address")]
        public string HomeAddress { get; set; } = "";

        [Display(Name = "Guardian Name")]
        public string? GuardianName { get; set; }

        [Display(Name = "Guardian Contact")]
        public string? GuardianContact { get; set; }

        [Display(Name = "Previous School")]
        public string? PreviousSchool { get; set; }

        [Display(Name = "Previous School Year")]
        public string? PreviousSchoolYear { get; set; }
    }
}
