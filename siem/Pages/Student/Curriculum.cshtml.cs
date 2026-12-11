using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Models;
using siem.Services;

namespace siem.Pages.Student;

[Authorize(Policy = "StudentOnly")]
public class CurriculumModel : PageModel
{
    private readonly StudentService _studentService;

    public CurriculumModel(StudentService studentService)
    {
        _studentService = studentService;
    }

    public StudentPortalProfile? Profile { get; set; }
    public List<CurriculumChecklistRow> Checklist { get; set; } = new List<CurriculumChecklistRow>();

    public async Task OnGetAsync()
    {
        ulong userId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var data = await _studentService.GetCurriculumChecklistAsync(userId);
        Profile = data.Profile;
        Checklist = data.Checklist;
    }
}
