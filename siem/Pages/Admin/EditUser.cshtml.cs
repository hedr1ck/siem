using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Models;
using siem.Services;

namespace siem.Pages.Admin;

[Authorize(Policy = "SysAdminOnly")]
public class EditUserModel : PageModel
{
    private readonly AdminService _adminService;

    public EditUserModel(AdminService adminService)
    {
        _adminService = adminService;
    }

    [BindProperty]
    public EditInput Input { get; set; } = new EditInput();

    [BindProperty]
    public string NewTempPassword { get; set; } = "";

    public List<RoleOption> Roles { get; set; } = new List<RoleOption>();
    public bool IsLockedOut { get; set; }

    [TempData]
    public string? StatusMessage { get; set; }

    [TempData]
    public string? ErrorMessage { get; set; }

    public async Task<IActionResult> OnGetAsync(ulong id)
    {
        Roles = await _adminService.GetRolesAsync();
        var detail = await _adminService.GetUserDetailAsync(id);
        if (detail == null)
        {
            return NotFound();
        }

        Input = new EditInput
        {
            Id = detail.Id,
            Username = detail.Username,
            Email = detail.Email,
            FirstName = detail.FirstName,
            MiddleName = detail.MiddleName,
            LastName = detail.LastName,
            ContactNumber = detail.ContactNumber,
            IsActive = detail.IsActive,
            RoleIds = detail.RoleIds
        };
        IsLockedOut = detail.IsLockedOut;
        return Page();
    }

    public async Task<IActionResult> OnPostSaveAsync()
    {
        Roles = await _adminService.GetRolesAsync();
        if (!ModelState.IsValid)
        {
            return Page();
        }

        ulong adminId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        string? ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        var result = await _adminService.UpdateUserAsync(new AdminUserDetail
        {
            Id = Input.Id,
            Username = Input.Username,
            Email = Input.Email,
            FirstName = Input.FirstName,
            MiddleName = Input.MiddleName,
            LastName = Input.LastName,
            ContactNumber = Input.ContactNumber,
            IsActive = Input.IsActive,
            RoleIds = Input.RoleIds
        }, adminId, ip);

        if (!result.Success)
        {
            ErrorMessage = result.Message;
            return Page();
        }

        StatusMessage = result.Message;
        return RedirectToPage("/Admin/Users");
    }

    public async Task<IActionResult> OnPostResetPasswordAsync()
    {
        ulong adminId = ulong.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        string? ip = HttpContext.Connection.RemoteIpAddress?.ToString();

        var result = await _adminService.ResetPasswordAsync(Input.Id, NewTempPassword, adminId, ip);
        if (!result.Success)
        {
            ErrorMessage = result.Message;
            return RedirectToPage(new { id = Input.Id });
        }

        StatusMessage = result.Message;
        return RedirectToPage(new { id = Input.Id });
    }

    public class EditInput
    {
        public ulong Id { get; set; }
        public string Username { get; set; } = "";

        [Required]
        [EmailAddress]
        public string Email { get; set; } = "";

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

        [Display(Name = "Account Active")]
        public bool IsActive { get; set; }

        public List<byte> RoleIds { get; set; } = new List<byte>();
    }
}
