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
    });

// Role-based policies
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("SysAdminOnly", p => p.RequireRole(RoleCodes.SysAdmin));
    options.AddPolicy("RegistrarOrAdmin", p => p.RequireRole(RoleCodes.Registrar, RoleCodes.SysAdmin));
    options.AddPolicy("AdmissionAccess", p => p.RequireRole(RoleCodes.Admission, RoleCodes.Registrar, RoleCodes.SysAdmin));
    options.AddPolicy("FacultyAccess", p => p.RequireRole(RoleCodes.Faculty, RoleCodes.DeptChair));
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
    options.Conventions.AuthorizeFolder("/Registrar", "RegistrarOrAdmin");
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