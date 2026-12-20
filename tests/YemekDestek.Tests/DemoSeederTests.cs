using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;

namespace YemekDestek.Tests;

public class DemoSeederTests
{
    [Fact]
    public async Task Development_seed_is_playable_and_does_not_repeat()
    {
        var clock = new FakeClock(TurkeyTime.ToUtc(TestWorld.Day1, new TimeOnly(12, 0)));
        using var factory = new AppFactory();
        using var app = factory.WithWebHostBuilder(b => b.UseEnvironment("Development")
            .UseSetting("Demo:Seed", "true").UseSetting("Demo:Password", AppFactory.Password)
            .ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)));
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(3, await db.Institutions.CountAsync(i => i.City == "Konya"));
        await DbInitializer.InitializeAsync(app.Services, false);
        Assert.Equal(3, await db.Institutions.CountAsync());
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var staff = await users.GetUsersInRoleAsync(Roles.Staff);
        Assert.Equal(3, staff.Select(s => s.InstitutionId).Distinct().Count());
        var applicants = await users.GetUsersInRoleAsync(Roles.Applicant);
        Assert.Equal(12, applicants.Count);
        Assert.True(await users.CheckPasswordAsync(applicants.First(), AppFactory.Password));
        Assert.Equal(14, await db.DistributionDays.CountAsync(d => d.Status == DistributionStatus.Completed));
        var today = await db.DistributionDays.Include(d => d.Applications).Where(d => d.Date == TestWorld.Day1).ToListAsync();
        var open = Assert.Single(today, d => DistributionService.GetPhase(d, clock.UtcNow) == DistributionPhase.Accepting);
        Assert.Contains(open.Applications, a => a.Status == ApplicationStatus.Pending);
        var pickup = Assert.Single(today, d => DistributionService.GetPhase(d, clock.UtcNow) == DistributionPhase.Pickup);
        Assert.NotEqual(open.InstitutionId, pickup.InstitutionId);
        Assert.Contains(pickup.Applications, a => a.Status == ApplicationStatus.Approved && a.PickupCode != null && a.QrToken != null);
        Assert.Contains(pickup.Applications, a => a.Status == ApplicationStatus.Delivered && a.DeliveredById != null);
        var waiting = Assert.Single(pickup.Applications, a => a.Status == ApplicationStatus.Waitlisted);
        Assert.True(await db.PriorityPasses.AnyAsync(p => p.SourceApplicationId == waiting.Id));
    }

    [Theory]
    [InlineData("Production", "true", AppFactory.Password)]
    [InlineData("Development", "false", AppFactory.Password)]
    [InlineData("Development", "true", "")]
    public async Task Seed_requires_development_opt_in_and_password(string environment, string seed, string password)
    {
        using var factory = new AppFactory();
        using var app = factory.WithWebHostBuilder(b => b.UseEnvironment(environment)
            .UseSetting("Demo:Seed", seed).UseSetting("Demo:Password", password));
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Institutions.AnyAsync());
    }
}
