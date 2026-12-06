using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Models;
using siem.Services;

namespace siem.Pages.Admin;

[Authorize(Policy = "SysAdminOnly")]
public class AuditLogsModel : PageModel
{
    private readonly AdminService _adminService;

    public AuditLogsModel(AdminService adminService)
    {
        _adminService = adminService;
    }

    public List<AdminAuditLogRow> Logs { get; set; } = new List<AdminAuditLogRow>();
    public List<string> Actions { get; set; } = new List<string>();

    [BindProperty(SupportsGet = true)]
    public string? Search { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? ActionFilter { get; set; }

    public async Task OnGetAsync()
    {
        Actions = await _adminService.GetDistinctAuditActionsAsync();
        Logs = await _adminService.GetAuditLogsAsync(Search, ActionFilter);
    }
}
