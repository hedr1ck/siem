using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Services;

namespace siem.Pages.Account;

public class ChangePasswordModel : PageModel
{
    private readonly AuthService _authService;

    public ChangePasswordModel(AuthService authService)
    {
        _authService = authService;
    }

    [BindProperty]
    public PasswordInput Input { get; set; } = new PasswordInput();

    public bool IsForced { get; set; }

    [TempData]
    public string? StatusMessage { get; set; }

    public void OnGet(bool forced = false)
    {
        IsForced = forced;
    }

    public async Task<IActionResult> OnPostAsync(bool forced = false)
    {
        IsForced = forced;

        if (!ModelState.IsValid)
        {
            return Page();
        }

        string? rawId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!ulong.TryParse(rawId, out ulong userId))
        {
            return RedirectToPage("/Account/Login");
        }

        string? ip = HttpContext.Connection.RemoteIpAddress?.ToString();
        var result = await _authService.ChangePasswordAsync(userId, Input.CurrentPassword, Input.NewPassword, ip);

        if (!result.Success)
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage);
            return Page();
        }

        var updatedPrincipal = await _authService.RefreshPrincipalAsync(userId);
        if (updatedPrincipal != null)
        {
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, updatedPrincipal);
        }

        StatusMessage = "Password updated.";
        return RedirectToPage("/Index");
    }

    public class PasswordInput
    {
        [Required]
        [DataType(DataType.Password)]
        [Display(Name = "Current Password")]
        public string CurrentPassword { get; set; } = "";

        [Required]
        [MinLength(8, ErrorMessage = "Password must be at least 8 characters.")]
        [DataType(DataType.Password)]
        [Display(Name = "New Password")]
        public string NewPassword { get; set; } = "";

        [Required]
        [DataType(DataType.Password)]
        [Compare(nameof(NewPassword), ErrorMessage = "Passwords do not match.")]
        [Display(Name = "Confirm Password")]
        public string ConfirmPassword { get; set; } = "";
    }
}
