using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Models;
using siem.Services;

namespace siem.Pages.Chair;

[Authorize(Policy = "DeptChairAccess")]
public class OfferingsModel : PageModel
{
    private readonly ChairService _chairService;

    public OfferingsModel(ChairService chairService)
    {
        _chairService = chairService;
    }

    public List<ChairDepartmentInfo> Departments { get; set; } = new List<ChairDepartmentInfo>();
    public List<ChairOfferingRow> Offerings { get; set; } = new List<ChairOfferingRow>();

    public async Task OnGetAsync()
    {
        ulong chairId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        Departments = await _chairService.GetAssignedDepartmentsAsync(chairId);
        Offerings = await _chairService.GetDepartmentOfferingsAsync(chairId);
    }
}
