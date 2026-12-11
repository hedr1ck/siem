using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Models;
using siem.Services;

namespace siem.Pages.Faculty;

public class IndexModel : PageModel
{
    private readonly FacultyService _facultyService;

    public IndexModel(FacultyService facultyService)
    {
        _facultyService = facultyService;
    }

    public List<FacultyOfferingItem> Offerings { get; set; } = new();
    public List<FacultyRosterRow> Roster { get; set; } = new();

    [BindProperty(SupportsGet = true)]
    public ulong? OfferingId { get; set; }

    [BindProperty]
    public List<FacultyGradeEntry> GradeEntries { get; set; } = new();

    [TempData]
    public string? Message { get; set; }

    [TempData]
    public bool IsError { get; set; }

    public async Task OnGetAsync()
    {
        ulong userId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        Offerings = await _facultyService.GetAssignedOfferingsAsync(userId);

        if (OfferingId.HasValue && OfferingId.Value > 0)
        {
            Roster = await _facultyService.GetRosterAsync(OfferingId.Value);
            GradeEntries = Roster.Select(r => new FacultyGradeEntry
            {
                EnrollmentItemId = r.EnrollmentItemId,
                MidtermPercentage = r.MidtermPercentage,
                FinalTermPercentage = r.FinalTermPercentage,
                FinalGradeCode = r.FinalGradeCode,
                Remarks = r.Remarks
            }).ToList();
        }
    }

    public async Task<IActionResult> OnPostSaveAsync(string mode)
    {
        ulong userId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var result = await _facultyService.SaveGradesAsync(userId, GradeEntries, mode);
        IsError = !result.Ok;
        Message = result.Message;
        return RedirectToPage(new { OfferingId });
    }
}