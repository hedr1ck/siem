using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Models;
using siem.Services;

namespace siem.Pages.Faculty;

[Authorize(Policy = "FacultyAccess")]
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
            bool ownsOffering = false;
            foreach (var item in Offerings)
            {
                if (item.SubjectOfferingId == OfferingId.Value)
                {
                    ownsOffering = true;
                    break;
                }
            }

            if (!ownsOffering)
            {
                OfferingId = null;
                IsError = true;
                Message = "You are not assigned to that subject offering.";
                return;
            }

            Roster = await _facultyService.GetRosterAsync(OfferingId.Value);
            GradeEntries = new List<FacultyGradeEntry>();
            foreach (var r in Roster)
            {
                GradeEntries.Add(new FacultyGradeEntry
                {
                    EnrollmentItemId = r.EnrollmentItemId,
                    MidtermPercentage = r.MidtermPercentage,
                    FinalTermPercentage = r.FinalTermPercentage,
                    FinalGradeCode = r.FinalGradeCode,
                    Remarks = r.Remarks
                });
            }
        }
    }

    public async Task<IActionResult> OnPostSaveAsync(string mode)
    {
        ulong userId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var result = await _facultyService.SaveGradesAsync(userId, GradeEntries, mode);
        IsError = !result.Success;
        Message = result.Message;
        return RedirectToPage(new { OfferingId });
    }
}