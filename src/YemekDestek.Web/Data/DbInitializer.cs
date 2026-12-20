using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;

namespace YemekDestek.Web.Data;

public class BootstrapAdminOptions
{
    public const string Section = "BootstrapAdmin";
    public string? Phone { get; set; }
    public string? Password { get; set; }
    public string FullName { get; set; } = "Sistem Yöneticisi";
}

/// <summary>Applies migrations, creates roles and, if configured, the first administrator. No credentials live in code.</summary>
public static class DbInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, bool applyMigrations)
    {
        await using var scope = services.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();
        var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("DbInitializer");

        if (applyMigrations) await db.Database.MigrateAsync();
        // Integration tests run on SQLite, where the SQL Server migrations do not apply.
        else if (sp.GetRequiredService<IConfiguration>().GetValue("Database:EnsureCreatedForTests", false)) await db.Database.EnsureCreatedAsync();

        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles.All)
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole(role));

        await EnsureAdminAsync(sp, logger);
        await DemoSeeder.SeedAsync(sp);
    }

    private static async Task EnsureAdminAsync(IServiceProvider sp, ILogger logger)
    {
        var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
        if ((await users.GetUsersInRoleAsync(Roles.Admin)).Count > 0) return;

        var options = sp.GetRequiredService<IConfiguration>().GetSection(BootstrapAdminOptions.Section).Get<BootstrapAdminOptions>();
        var phone = PhoneNumber.Normalize(options?.Phone);
        if (phone is null || string.IsNullOrWhiteSpace(options?.Password))
        {
            logger.LogWarning("No administrator exists. Set BootstrapAdmin:Phone and BootstrapAdmin:Password to create one.");
            return;
        }

        var admin = new ApplicationUser
        {
            UserName = phone,
            PhoneNumber = phone,
            FullName = options.FullName,
            CreatedAt = DateTime.UtcNow,
            MustChangePassword = true
        };
        var result = await users.CreateAsync(admin, options.Password);
        if (!result.Succeeded)
        {
            logger.LogError("Bootstrap administrator could not be created: {Errors}", string.Join("; ", result.Errors.Select(e => e.Code)));
            return;
        }
        await users.AddToRoleAsync(admin, Roles.Admin);
        logger.LogInformation("Bootstrap administrator created; the password must be changed at first sign-in.");
    }
}
