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

        // Count regular vs at-risk students and compute average GWA
        int regularCount = 0;
        int atRiskCount = 0;
        decimal gwaTotal = 0m;
        int gwaCount = 0;

        foreach (var student in Students)
        {
            if (student.AcademicStanding == "Regular")
            {
                regularCount++;
            }
            else if (student.AcademicStanding != "Graduated")
            {
                atRiskCount++;
            }

            if (student.CumulativeGwa.HasValue)
            {
                gwaTotal += student.CumulativeGwa.Value;
                gwaCount++;
            }
        }

        RegularCount = regularCount;
        AtRiskCount = atRiskCount;
        if (gwaCount > 0)
        {
            AverageGwa = Math.Round(gwaTotal / gwaCount, 4);
        }
    }
}
