using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using siem.Services;

namespace siem.Pages.Account;

public class LogoutModel : PageModel
{
    private readonly AuthService _authService;

    public LogoutModel(AuthService authService)
    {
        _authService = authService;
    }

    public IActionResult OnGet()
    {
        return RedirectToPage("/Index");
    }

    public async Task<IActionResult> OnPostAsync()
    {
        string? rawId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (ulong.TryParse(rawId, out ulong userId))
        {
            string? ip = HttpContext.Connection.RemoteIpAddress?.ToString();
            await _authService.LogActionAsync(userId, "LOGOUT", "users", userId.ToString(), "Signed out", ip);
        }

        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToPage("/Account/Login");
    }
}
