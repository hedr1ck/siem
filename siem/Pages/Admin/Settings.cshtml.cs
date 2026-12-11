using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Models;
using siem.Services;

namespace siem.Pages.Admin;

[Authorize(Policy = "SysAdminOnly")]
public class SettingsModel : PageModel
{
    private readonly AdminService _adminService;

    public SettingsModel(AdminService adminService)
    {
        _adminService = adminService;
    }

    public List<AcademicTermRow> Terms { get; set; } = new List<AcademicTermRow>();

    [BindProperty]
    public GeneralSettingsInput General { get; set; } = new GeneralSettingsInput();

    [BindProperty]
    public NewTermInput NewTerm { get; set; } = new NewTermInput();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync()
    {
        await LoadPageDataAsync();
    }

    public async Task<IActionResult> OnPostSaveSettingsAsync()
    {
        if (!ModelState.IsValid)
        {
            Terms = await _adminService.GetAcademicTermsAsync();
            return Page();
        }

        ulong adminId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        string? ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        var values = new Dictionary<string, string>
        {
            ["institution_name"] = General.InstitutionName,
            ["default_max_units"] = General.DefaultMaxUnits.ToString("0.0"),
            ["max_upload_size_mb"] = General.MaxUploadSizeMb.ToString(),
            ["inc_completion_months"] = General.IncCompletionMonths.ToString()
        };

        var result = await _adminService.SaveSettingsAsync(values, adminId, ip);
        if (result.Success) StatusMessage = result.Message;
        else ErrorMessage = result.Message;

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostCreateTermAsync()
    {
        if (string.IsNullOrWhiteSpace(NewTerm.SchoolYear) || NewTerm.StartDate >= NewTerm.EndDate)
        {
            ErrorMessage = "Enter a valid school year and date range.";
            await LoadPageDataAsync();
            return Page();
        }

        ulong adminId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        string? ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        DateTime enrollmentStart = NewTerm.StartDate.AddDays(-14);
        DateTime enrollmentEnd = NewTerm.StartDate.AddDays(7);

        var result = await _adminService.CreateAcademicTermAsync(
            NewTerm.SchoolYear,
            NewTerm.Semester,
            NewTerm.StartDate,
            NewTerm.EndDate,
            enrollmentStart,
            enrollmentEnd,
            24.0m,
            adminId,
            ip);

        if (result.Success) StatusMessage = result.Message;
        else ErrorMessage = result.Message;

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostSetCurrentTermAsync(uint termId)
    {
        ulong adminId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        string? ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        var result = await _adminService.UpdateTermAsync(termId, "Open for Enrollment", true, adminId, ip);
        if (result.Success) StatusMessage = "Active academic term updated.";
        else ErrorMessage = result.Message;

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostChangeStatusAsync(uint termId, string status)
    {
        ulong adminId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        string? ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        var result = await _adminService.UpdateTermAsync(termId, status, false, adminId, ip);
        if (result.Success) StatusMessage = "Term status updated.";
        else ErrorMessage = result.Message;

        return RedirectToPage();
    }

    private async Task LoadPageDataAsync()
    {
        var items = await _adminService.GetSystemSettingsAsync();
        var map = new Dictionary<string, string>();
        foreach (var item in items)
        {
            map[item.Key] = item.Value;
        }

        General = new GeneralSettingsInput
        {
            InstitutionName = map.GetValueOrDefault("institution_name", ""),
            DefaultMaxUnits = decimal.TryParse(map.GetValueOrDefault("default_max_units"), out var units) ? units : 24.0m,
            MaxUploadSizeMb = int.TryParse(map.GetValueOrDefault("max_upload_size_mb"), out var mb) ? mb : 5,
            IncCompletionMonths = int.TryParse(map.GetValueOrDefault("inc_completion_months"), out var months) ? months : 12
        };

        Terms = await _adminService.GetAcademicTermsAsync();
    }

    public class GeneralSettingsInput
    {
        [Required]
        [Display(Name = "Institution Name")]
        public string InstitutionName { get; set; } = "";

        [Range(3, 30)]
        [Display(Name = "Default Max Units per Semester")]
        public decimal DefaultMaxUnits { get; set; } = 24.0m;

        [Range(1, 50)]
        [Display(Name = "Max Document Upload Size (MB)")]
        public int MaxUploadSizeMb { get; set; } = 5;

        [Range(1, 24)]
        [Display(Name = "INC Grade Completion Period (Months)")]
        public int IncCompletionMonths { get; set; } = 12;
    }

    public class NewTermInput
    {
        [Display(Name = "School Year")]
        public string SchoolYear { get; set; } = "2026-2027";

        public string Semester { get; set; } = "2nd Semester";

        [DataType(DataType.Date)]
        [Display(Name = "Start Date")]
        public DateTime StartDate { get; set; } = DateTime.Today.AddMonths(1);

        [DataType(DataType.Date)]
        [Display(Name = "End Date")]
        public DateTime EndDate { get; set; } = DateTime.Today.AddMonths(5);
    }
}
