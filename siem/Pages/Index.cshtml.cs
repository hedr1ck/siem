using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Models;
using siem.Services;

namespace siem.Pages;

public class IndexModel : PageModel
{
    private readonly DashboardService _dashboardService;

    public IndexModel(DashboardService dashboardService)
    {
        _dashboardService = dashboardService;
    }

    public DashboardData Data { get; set; } = new DashboardData();
    public HashSet<string> Roles { get; set; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public async Task OnGetAsync()
    {
        string? rawId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!ulong.TryParse(rawId, out ulong userId))
        {
            return;
        }

        foreach (var claim in User.FindAll(ClaimTypes.Role))
        {
            Roles.Add(claim.Value);
        }

        Data = await _dashboardService.GetDashboardAsync(userId, Roles);
    }

    public bool HasRole(string roleCode)
    {
        return Roles.Contains(roleCode);
    }
}
