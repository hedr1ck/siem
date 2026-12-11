using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using siem.Data;
using siem.Models;
using siem.Services;

var builder = WebApplication.CreateBuilder(args);

// Database and application services
builder.Services.AddSingleton<DatabaseHelper>();
builder.Services.AddScoped<IPasswordHasher<UserAccount>, PasswordHasher<UserAccount>>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<AdminService>();
builder.Services.AddScoped<ChairService>();
builder.Services.AddScoped<StudentService>();
builder.Services.AddScoped<AdmissionService>();
builder.Services.AddScoped<FacultyService>();

// Cookie authentication
int timeoutMinutes = builder.Configuration.GetValue("Security:SessionIdleTimeoutMinutes", 60);
builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "siem_auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromMinutes(timeoutMinutes);
        options.SlidingExpiration = true;
        options.Events = new CookieAuthenticationEvents
        {
            OnValidatePrincipal = async context =>
            {
                string? rawId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                if (!ulong.TryParse(rawId, out ulong userId))
                {
                    context.RejectPrincipal();
                    return;
                }

                var authService = context.HttpContext.RequestServices.GetRequiredService<AuthService>();
                var freshPrincipal = await authService.RefreshPrincipalAsync(userId);
                if (freshPrincipal == null)
                {
                    context.RejectPrincipal();
                    return;
                }

                context.ReplacePrincipal(freshPrincipal);
                context.ShouldRenew = true;
            }
        };
    });

// Role-based policies (strict 1-to-1 with roles assigned by System Admin)
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("SysAdminOnly", p => p.RequireRole(RoleCodes.SysAdmin));
    options.AddPolicy("RegistrarOnly", p => p.RequireRole(RoleCodes.Registrar));
    options.AddPolicy("AdmissionAccess", p => p.RequireRole(RoleCodes.Admission));
    options.AddPolicy("FacultyAccess", p => p.RequireRole(RoleCodes.Faculty));
    options.AddPolicy("StudentOnly", p => p.RequireRole(RoleCodes.Student));
    options.AddPolicy("DeptChairAccess", p => p.RequireRole(RoleCodes.DeptChair));
});

// Protect all pages by default except Login, AccessDenied, and Error
builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/");
    options.Conventions.AuthorizeFolder("/Admin", "SysAdminOnly");
    options.Conventions.AuthorizeFolder("/Chair", "DeptChairAccess");
    options.Conventions.AuthorizeFolder("/Admission", "AdmissionAccess");
    options.Conventions.AuthorizeFolder("/Registrar", "RegistrarOnly");
    options.Conventions.AuthorizeFolder("/Faculty", "FacultyAccess");
    options.Conventions.AuthorizeFolder("/Student", "StudentOnly");
    options.Conventions.AllowAnonymousToPage("/Account/Login");
    options.Conventions.AllowAnonymousToPage("/Account/AccessDenied");
    options.Conventions.AllowAnonymousToPage("/Error");
});

var app = builder.Build();

// Initialize placeholder passwords for seeded dev accounts if configured
using (var scope = app.Services.CreateScope())
{
    var authService = scope.ServiceProvider.GetRequiredService<AuthService>();
    await authService.InitializeSeedPasswordsAsync();
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

// Basic security HTTP headers
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Frame-Options"] = "DENY";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; frame-ancestors 'none'; base-uri 'self'; form-action 'self';";
    await next();
});

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages().WithStaticAssets();

app.Run();