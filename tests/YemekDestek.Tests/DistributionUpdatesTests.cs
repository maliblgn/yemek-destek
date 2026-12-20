using System.Text.Json;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;

namespace YemekDestek.Tests;

public class DistributionUpdatesTests(AppFactory factory) : IClassFixture<AppFactory>
{
    [Fact]
    public async Task Public_updates_return_aggregate_counts_for_today_without_personal_data()
    {
        var id = await factory.WithDbAsync(async db =>
        {
            var now = DateTime.UtcNow;
            var today = TurkeyTime.Today(TimeProvider.System);
            var inst = new Institution { Name = "Update Test", City = "Konya", District = "Meram", Address = "Test", CreatedAt = now };
            var user = new ApplicationUser { UserName = "private-user", FullName = "Hidden Applicant Name", CreatedAt = now };
            var day = new DistributionDay
            {
                Institution = inst,
                Date = today,
                Capacity = 0,
                CreatedAt = now,
                ApplicationOpensAt = now.AddMinutes(-1),
                ApplicationClosesAt = now.AddMinutes(10),
                PickupStartsAt = now.AddMinutes(20),
                PickupEndsAt = now.AddMinutes(30)
            };
            db.MealApplications.Add(new MealApplication { Applicant = user, DistributionDay = day, DistributionDate = today, CreatedAt = now, StatusChangedAt = now });
            db.DistributionDays.Add(new DistributionDay { Institution = inst, Date = today.AddDays(1), Capacity = 5, CreatedAt = now });
            await db.SaveChangesAsync(); return day.Id;
        });
        using var client = factory.NewClient();
        var response = await client.GetAsync("/Home/DistributionUpdates");
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync();
        Assert.DoesNotContain("Hidden Applicant Name", body);
        Assert.DoesNotContain("private-user", body);
        using var json = JsonDocument.Parse(body);
        var days = json.RootElement.GetProperty("distributions").EnumerateArray().ToList();
        Assert.Single(days);
        Assert.Equal(id, days[0].GetProperty("id").GetInt32());
        Assert.Equal(0, days[0].GetProperty("capacity").GetInt32());
        Assert.Equal(1, days[0].GetProperty("applications").GetInt32());
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
        var html = await client.GetStringAsync("/");
        Assert.Contains("Porsiyon sayısı henüz belli değil", html);
        Assert.Contains("data-countdown-value", html);
    }
}
