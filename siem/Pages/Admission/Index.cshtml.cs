using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Models;
using siem.Services;

namespace siem.Pages.Admission;

[Authorize(Policy = "AdmissionAccess")]
public class IndexModel : PageModel
{
    private readonly AdmissionService _admissionService;

    public IndexModel(AdmissionService admissionService)
    {
        _admissionService = admissionService;
    }

    public AdmissionStats Stats { get; set; } = new AdmissionStats();
    public List<AdmissionStudentRow> Students { get; set; } = new List<AdmissionStudentRow>();
    public List<AdmissionCurriculumOption> Curricula { get; set; } = new List<AdmissionCurriculumOption>();

    [BindProperty(SupportsGet = true)]
    public string? Search { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? ClassificationFilter { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? ProgramFilter { get; set; }

    [BindProperty]
    public RegisterStudentInput NewStudent { get; set; } = new RegisterStudentInput();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync()
    {
        await LoadPageDataAsync();
        if (string.IsNullOrWhiteSpace(NewStudent.StudentNumber))
        {
            NewStudent.StudentNumber = await _admissionService.GenerateNextStudentNumberAsync();
        }
    }

    public async Task<IActionResult> OnPostRegisterAsync()
    {
        if (!ModelState.IsValid)
        {
            await LoadPageDataAsync();
            return Page();
        }

        ulong officerId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        string? ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        var detail = new AdmissionStudentDetail
        {
            StudentNumber = NewStudent.StudentNumber,
            FirstName = NewStudent.FirstName,
            MiddleName = NewStudent.MiddleName,
            LastName = NewStudent.LastName,
            Email = NewStudent.Email,
            ContactNumber = NewStudent.ContactNumber,
            CurriculumId = NewStudent.CurriculumId,
            YearLevel = NewStudent.YearLevel,
            Classification = NewStudent.Classification,
            AcademicStanding = NewStudent.AcademicStanding,
            DateOfBirth = NewStudent.DateOfBirth,
            Sex = NewStudent.Sex,
            CivilStatus = NewStudent.CivilStatus,
            Nationality = NewStudent.Nationality,
            HomeAddress = NewStudent.HomeAddress,
            GuardianName = NewStudent.GuardianName,
            GuardianContact = NewStudent.GuardianContact,
            PreviousSchool = NewStudent.PreviousSchool,
            PreviousSchoolYear = NewStudent.PreviousSchoolYear,
            AdmissionDate = DateTime.Today
        };

        var result = await _admissionService.RegisterStudentAsync(
            detail, NewStudent.TempPassword, officerId, ip);

        if (!result.Success)
        {
            ErrorMessage = result.Message;
            await LoadPageDataAsync();
            return Page();
        }

        StatusMessage = result.Message + " You can now upload admission documents below.";
        return RedirectToPage("/Admission/StudentDetails", new { id = result.NewStudentId });
    }

    private async Task LoadPageDataAsync()
    {
        Stats = await _admissionService.GetStatsAsync();
        Curricula = await _admissionService.GetCurriculumOptionsAsync(activeOnly: true);
        Students = await _admissionService.GetStudentsAsync(Search, ClassificationFilter, ProgramFilter);
    }

    public class RegisterStudentInput
    {
        [Required]
        [Display(Name = "Student Number")]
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
        [MinLength(8, ErrorMessage = "Minimum 8 characters.")]
        [DataType(DataType.Password)]
        [Display(Name = "Temporary Password")]
        public string TempPassword { get; set; } = "";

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
        public DateTime DateOfBirth { get; set; } = new DateTime(2007, 1, 1);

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
