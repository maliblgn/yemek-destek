using System.Globalization;
using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

builder.Services.AddDbContext<AppDbContext>(o =>
    o.UseSqlServer(config.GetConnectionString("Default") ?? throw new InvalidOperationException("ConnectionStrings:Default is not set.")));

builder.Services
    .AddIdentity<ApplicationUser, IdentityRole>(o =>
    {
        o.User.RequireUniqueEmail = false;
        o.User.AllowedUserNameCharacters = "+0123456789abcdefghijklmnopqrstuvwxyz-";
        o.Password.RequiredLength = 8;
        o.Password.RequireDigit = true;
        o.Password.RequireLowercase = false;
        o.Password.RequireUppercase = false;
        o.Password.RequireNonAlphanumeric = false;
        o.Password.RequiredUniqueChars = 4;
        o.Lockout.MaxFailedAccessAttempts = 5;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.Lockout.AllowedForNewUsers = true;
        o.SignIn.RequireConfirmedAccount = false;
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddErrorDescriber<TurkishIdentityErrorDescriber>()
    .AddClaimsPrincipalFactory<AppClaimsPrincipalFactory>()
    .AddDefaultTokenProviders();

// Suspensions, role and institution changes update the security stamp; this bounds how long an old cookie stays valid.
builder.Services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromMinutes(2));

builder.Services.ConfigureApplicationCookie(o =>
{
    o.LoginPath = "/giris";
    o.LogoutPath = "/Account/Logout";
    o.AccessDeniedPath = "/Account/AccessDenied";
    o.Cookie.Name = "yd.auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromDays(7);
    o.SlidingExpiration = true;
});

builder.Services.AddAntiforgery(o =>
{
    o.Cookie.Name = "yd.af";
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
});

var keysPath = config["DataProtection:KeysPath"];
if (!string.IsNullOrWhiteSpace(keysPath))
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keysPath)).SetApplicationName("YemekDestek");

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    var authPerMinute = config.GetValue("RateLimits:AuthPerMinute", 60);
    o.AddPolicy(RateLimits.Auth, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = authPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy(RateLimits.DistributionUpdates, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 600, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    o.AddPolicy(RateLimits.Lookup, ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.Identity?.Name ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 40, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

builder.Services.AddControllersWithViews(o =>
{
    o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
    o.Filters.Add<MustChangePasswordFilter>();
    var m = o.ModelBindingMessageProvider;
    m.SetValueMustNotBeNullAccessor(_ => "Bu alan zorunludur.");
    m.SetAttemptedValueIsInvalidAccessor((value, _) => $"'{value}' geçerli bir değer değil.");
    m.SetMissingBindRequiredValueAccessor(_ => "Bu alan zorunludur.");
    m.SetValueIsInvalidAccessor(_ => "Girilen değer geçersiz.");
    m.SetValueMustBeANumberAccessor(_ => "Bu alan bir sayı olmalıdır.");
    m.SetMissingKeyOrValueAccessor(() => "Bu alan zorunludur.");
    m.SetUnknownValueIsInvalidAccessor(_ => "Girilen değer geçersiz.");
    m.SetNonPropertyAttemptedValueIsInvalidAccessor(value => $"'{value}' geçerli bir değer değil.");
    m.SetNonPropertyUnknownValueIsInvalidAccessor(() => "Girilen değer geçersiz.");
    m.SetNonPropertyValueMustBeANumberAccessor(() => "Bu alan bir sayı olmalıdır.");
    m.SetMissingRequestBodyRequiredValueAccessor(() => "İstek gövdesi boş olamaz.");
});

// Keep Turkish characters as-is in rendered HTML instead of numeric entities; still HTML-safe.
builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(o =>
    o.TextEncoderSettings = new System.Text.Encodings.Web.TextEncoderSettings(System.Text.Unicode.UnicodeRanges.All));

builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<DistributionService>();
builder.Services.AddScoped<ApplicationService>();
builder.Services.AddScoped<DeliveryService>();
builder.Services.AddScoped<DataRetentionService>();
builder.Services.AddScoped<ReportService>();
builder.Services.AddScoped<UserAdminService>();
builder.Services.AddScoped<DashboardService>();
builder.Services.AddScoped<AnnouncementService>();
builder.Services.AddScoped<InstitutionRequestService>();
builder.Services.AddScoped<ReportPageBuilder>();
builder.Services.AddSingleton<QrCodeService>();
builder.Services.AddSingleton<ISmsSender, NullSmsSender>();
if (config.GetValue("Scheduler:Enabled", true))
    builder.Services.AddHostedService<DistributionScheduler>();
builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database", tags: ["ready"]);

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    // Preserve the framework's loopback defaults; never trust every sender.
    foreach (var value in config.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [])
    {
        if (string.IsNullOrWhiteSpace(value)) continue;
        if (!IPAddress.TryParse(value, out var address))
            throw new InvalidOperationException("ReverseProxy:KnownProxies contains an invalid IP address.");
        o.KnownProxies.Add(address);
    }
    foreach (var value in config.GetSection("ReverseProxy:KnownNetworks").Get<string[]>() ?? [])
    {
        if (string.IsNullOrWhiteSpace(value)) continue;
        if (!System.Net.IPNetwork.TryParse(value, out var network) || network.PrefixLength == 0)
            throw new InvalidOperationException("ReverseProxy:KnownNetworks must contain specific CIDR networks, not all addresses.");
        o.KnownIPNetworks.Add(network);
    }
});

var app = builder.Build();

var turkish = new CultureInfo("tr-TR");
CultureInfo.DefaultThreadCurrentCulture = turkish;
CultureInfo.DefaultThreadCurrentUICulture = turkish;

if (config.GetValue("ReverseProxy:Enabled", false)) app.UseForwardedHeaders();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseStatusCodePagesWithReExecute("/Home/Status/{0}");
app.UseSecurityHeaders();
if (config.GetValue("HttpsRedirection:Enabled", true)) app.UseHttpsRedirection();

app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(turkish),
    SupportedCultures = [turkish],
    SupportedUICultures = [turkish]
});

app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapStaticAssets();
app.MapHealthChecks("/health");
app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });

app.MapControllerRoute("login", "giris", new { controller = "Account", action = "Login" });
app.MapControllerRoute("register", "kayit", new { controller = "Account", action = "Register" });
app.MapControllerRoute("kvkk", "kvkk", new { controller = "Legal", action = "Kvkk" });
app.MapAreaControllerRoute("admin", "Admin", "yonetim/{controller=Dashboard}/{action=Index}/{id?}");
app.MapAreaControllerRoute("staff", "Staff", "gorevli/{controller=Dashboard}/{action=Index}/{id?}");
app.MapAreaControllerRoute("applicant", "Applicant", "panel/{controller=Dashboard}/{action=Index}/{id?}");
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}").WithStaticAssets();

await DbInitializer.InitializeAsync(app.Services, config.GetValue("Database:MigrateOnStartup", true));

app.Run();

public partial class Program;
