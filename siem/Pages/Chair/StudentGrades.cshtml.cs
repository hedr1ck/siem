using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Models;
using siem.Services;

namespace siem.Pages.Chair;

[Authorize(Policy = "DeptChairAccess")]
public class StudentGradesModel : PageModel
{
    private readonly ChairService _chairService;

    public StudentGradesModel(ChairService chairService)
    {
        _chairService = chairService;
    }

    public ChairStudentHeader Student { get; set; } = new ChairStudentHeader();
    public List<StudentGradeRecordRow> Grades { get; set; } = new List<StudentGradeRecordRow>();

    public async Task<IActionResult> OnGetAsync(ulong id)
    {
        ulong chairId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var result = await _chairService.GetStudentGradesAsync(chairId, id);

        if (result.Header == null)
        {
            return RedirectToPage("/Account/AccessDenied");
        }

        Student = result.Header;
        Grades = result.Grades;
        return Page();
    }
}
