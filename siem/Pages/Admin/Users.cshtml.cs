using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Models;
using siem.Services;

namespace siem.Pages.Admin;

[Authorize(Policy = "SysAdminOnly")]
public class UsersModel : PageModel
{
    private readonly AdminService _adminService;

    public UsersModel(AdminService adminService)
    {
        _adminService = adminService;
    }

    public List<AdminUserRow> Users { get; set; } = new List<AdminUserRow>();
    public List<RoleOption> Roles { get; set; } = new List<RoleOption>();

    [BindProperty(SupportsGet = true)]
    public string? Search { get; set; }

    [BindProperty(SupportsGet = true)]
    public string? RoleFilter { get; set; }

    [BindProperty]
    public CreateUserInput NewUser { get; set; } = new CreateUserInput();

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task OnGetAsync()
    {
        Roles = await _adminService.GetRolesAsync();
        Users = await _adminService.GetUsersAsync(Search, RoleFilter);
    }

    public async Task<IActionResult> OnPostCreateAsync()
    {
        Roles = await _adminService.GetRolesAsync();

        if (!ModelState.IsValid)
        {
            Users = await _adminService.GetUsersAsync(Search, RoleFilter);
            return Page();
        }

        ulong adminId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        string? ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        var result = await _adminService.CreateUserAsync(
            NewUser.Username,
            NewUser.Email,
            NewUser.TempPassword,
            NewUser.FirstName,
            NewUser.MiddleName,
            NewUser.LastName,
            NewUser.ContactNumber,
            NewUser.SelectedRoleIds,
            adminId,
            ip);

        if (!result.Success)
        {
            ErrorMessage = result.Message;
            Users = await _adminService.GetUsersAsync(Search, RoleFilter);
            return Page();
        }

        StatusMessage = result.Message;
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostUnlockAsync(ulong userId)
    {
        ulong adminId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        string? ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        var result = await _adminService.UnlockUserAsync(userId, adminId, ip);
        StatusMessage = result.Message;
        return RedirectToPage(new { Search, RoleFilter });
    }

    public class CreateUserInput
    {
        [Required]
        public string Username { get; set; } = "";

        [Required]
        [EmailAddress]
        public string Email { get; set; } = "";

        [Required]
        [MinLength(8, ErrorMessage = "Minimum 8 characters.")]
        [DataType(DataType.Password)]
        [Display(Name = "Temporary Password")]
        public string TempPassword { get; set; } = "";

        [Required]
        [Display(Name = "First Name")]
        public string FirstName { get; set; } = "";

        [Display(Name = "Middle Name")]
        public string? MiddleName { get; set; }

        [Required]
        [Display(Name = "Last Name")]
        public string LastName { get; set; } = "";

        [Display(Name = "Contact Number")]
        public string? ContactNumber { get; set; }

        public List<byte> SelectedRoleIds { get; set; } = new List<byte>();
    }
}
