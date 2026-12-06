using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Models;
using siem.Services;

namespace siem.Pages.Student;

[Authorize(Policy = "StudentOnly")]
public class GradesModel : PageModel
{
    private readonly StudentService _studentService;

    public GradesModel(StudentService studentService)
    {
        _studentService = studentService;
    }

    public StudentGradesPageData? PageData { get; set; }

    public async Task OnGetAsync()
    {
        ulong userId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        PageData = await _studentService.GetGradesPageDataAsync(userId);
    }
}
