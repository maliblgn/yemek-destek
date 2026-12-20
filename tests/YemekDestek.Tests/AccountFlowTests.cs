using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;

namespace YemekDestek.Tests;

public class AccountFlowTests
{
    [Fact]
    public async Task Reset_replaces_password_and_forces_change_without_removing_credentials()
    {
        using var factory = new AppFactory();
        var user = await factory.CreateUserAsync("5551112233", Roles.Applicant);
        using var scope = factory.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<UserAdminService>();
        var result = await service.ResetPasswordAsync(user.Id, Roles.Applicant);
        Assert.True(result.Succeeded, result.Error);
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var updated = (await manager.FindByIdAsync(user.Id))!;
        Assert.True(updated.MustChangePassword);
        Assert.True(await manager.CheckPasswordAsync(updated, result.Value!));
        Assert.False(await manager.CheckPasswordAsync(updated, AppFactory.Password));
    }

    [Fact]
    public async Task Staff_cannot_reset_account_with_additional_admin_role()
    {
        using var factory = new AppFactory();
        var user = await factory.CreateUserAsync("5551112244", Roles.Applicant);
        using var scope = factory.Services.CreateScope();
        var manager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var loaded = (await manager.FindByIdAsync(user.Id))!;
        Assert.True((await manager.AddToRoleAsync(loaded, Roles.Admin)).Succeeded);
        var result = await scope.ServiceProvider.GetRequiredService<UserAdminService>().ResetPasswordAsync(user.Id, Roles.Applicant);
        Assert.False(result.Succeeded);
        Assert.True(await manager.CheckPasswordAsync(loaded, AppFactory.Password));
    }

    [Theory]
    [InlineData(Roles.Admin, "/yonetim", "/yonetim/Institutions", "/yonetim/Staff", "/yonetim/Users", "/yonetim/InstitutionRequests", "/yonetim/Reports", "/yonetim/Announcements", "/yonetim/Feedback", "/yonetim/Audit", "/yonetim/Settings")]
    [InlineData(Roles.Applicant, "/panel", "/panel/Notifications", "/Account/Profile", "/Account/ChangePassword")]
    [InlineData(Roles.Staff, "/gorevli", "/gorevli/Days", "/gorevli/Counter", "/gorevli/Delivery", "/gorevli/Reports", "/gorevli/Announcements")]
    public async Task Role_pages_render_and_inactive_institution_blocks_staff(string role, params string[] urls)
    {
        using var factory = new AppFactory();
        var institution = await factory.WithDbAsync(async db =>
        {
            var i = new Institution { Name = "Akış Testi", Address = "Adres", City = "Konya", District = "Merkez", IsActive = true, CreatedAt = DateTime.UtcNow };
            db.Institutions.Add(i); await db.SaveChangesAsync(); return i.Id;
        });
        await factory.CreateUserAsync("5551112255", role, role == Roles.Staff ? institution : null);
        using var client = factory.NewClient();
        var html = await client.GetStringAsync("/giris");
        var token = Regex.Match(html, "name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"").Groups[1].Value;
        var login = await client.PostAsync("/giris", new FormUrlEncodedContent(new Dictionary<string, string> { ["Phone"] = "5551112255", ["Password"] = AppFactory.Password, ["__RequestVerificationToken"] = token }));
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        foreach (var url in urls) Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(url)).StatusCode);
        if (role == Roles.Staff)
        {
            await factory.WithDbAsync(async db => { (await db.Institutions.FindAsync(institution))!.IsActive = false; await db.SaveChangesAsync(); return true; });
            foreach (var url in urls) Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync(url)).StatusCode);
        }
    }
}
