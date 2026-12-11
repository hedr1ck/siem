using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Models;
using siem.Services;

namespace siem.Pages.Student;

[Authorize(Policy = "StudentOnly")]
public class IndexModel : PageModel
{
    private readonly StudentService _studentService;

    public IndexModel(StudentService studentService)
    {
        _studentService = studentService;
    }

    public StudentPortalProfile? Profile { get; set; }
    public StudentEnrollmentSummary? Enrollment { get; set; }
    public List<AvailableOfferingRow> Offerings { get; set; } = new List<AvailableOfferingRow>();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync()
    {
        ulong userId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var data = await _studentService.GetEnrollmentPageDataAsync(userId);
        Profile = data.Profile;
        Enrollment = data.Enrollment;
        Offerings = data.Offerings;
    }

    public async Task<IActionResult> OnPostEnrollAsync(ulong offeringId)
    {
        ulong userId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        string? ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        var result = await _studentService.EnrollInOfferingAsync(userId, offeringId, ip);
        if (result.Success) StatusMessage = result.Message;
        else ErrorMessage = result.Message;

        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDropAsync(ulong itemId)
    {
        ulong userId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        string? ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        var result = await _studentService.DropEnrolledSubjectAsync(userId, itemId, ip);
        if (result.Success) StatusMessage = result.Message;
        else ErrorMessage = result.Message;

        return RedirectToPage();
    }
}
