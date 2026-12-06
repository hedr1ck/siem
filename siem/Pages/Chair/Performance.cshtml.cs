using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Models;
using siem.Services;

namespace siem.Pages.Chair;

[Authorize(Policy = "DeptChairAccess")]
public class PerformanceModel : PageModel
{
    private readonly ChairService _chairService;

    public PerformanceModel(ChairService chairService)
    {
        _chairService = chairService;
    }

    public List<ChairDepartmentInfo> Departments { get; set; } = new List<ChairDepartmentInfo>();
    public List<ProgramOption> Programs { get; set; } = new List<ProgramOption>();
    public List<StudentPerformanceRow> Students { get; set; } = new List<StudentPerformanceRow>();
    public List<SubjectPerformanceRow> SubjectStats { get; set; } = new List<SubjectPerformanceRow>();

    [BindProperty(SupportsGet = true)]
    public string? ProgramFilter { get; set; }

    [BindProperty(SupportsGet = true)]
    public byte? YearFilter { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? StandingFilter { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? Search { get; set; }

    public int RegularCount { get; set; }
    public int AtRiskCount { get; set; }
    public decimal? AverageGwa { get; set; }

    public async Task OnGetAsync()
    {
        ulong chairId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        Departments = await _chairService.GetAssignedDepartmentsAsync(chairId);
        Programs = await _chairService.GetDepartmentProgramsAsync(chairId);
        Students = await _chairService.GetStudentPerformanceAsync(chairId, ProgramFilter, YearFilter, StandingFilter, Search);
        SubjectStats = await _chairService.GetSubjectPerformanceAsync(chairId);

        RegularCount = Students.Count(s => s.AcademicStanding == "Regular");
        AtRiskCount = Students.Count(s => s.AcademicStanding != "Regular" && s.AcademicStanding != "Graduated");

        var gwaValues = Students.Where(s => s.CumulativeGwa.HasValue).Select(s => s.CumulativeGwa!.Value).ToList();
        if (gwaValues.Count > 0)
        {
            AverageGwa = Math.Round(gwaValues.Average(), 4);
        }
    }
}
