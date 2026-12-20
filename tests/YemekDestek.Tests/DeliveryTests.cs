using YemekDestek.Web.Domain;
using YemekDestek.Web.Services;

namespace YemekDestek.Tests;

public class DeliveryTests
{
    private static readonly DateOnly Day1 = TestWorld.Day1;

    private static async Task<(TestWorld W, Institution Inst, int Day, int Approved, int Waitlisted)> AllocatedDayAsync()
    {
        var w = new TestWorld();
        var inst = w.AddInstitution();
        var day = await w.OpenDayAsync(inst, Day1, 1);
        var approved = await w.ApplyAsync(w.AddUser("A"), day);
        var waitlisted = await w.ApplyAsync(w.AddUser("B"), day);
        w.SetLocal(Day1, 14, 0);
        await w.Distribution.ProcessDueAsync();
        return (w, inst, day, approved, waitlisted);
    }

    [Fact]
    public async Task Code_lookup_finds_the_application_and_delivery_succeeds_once()
    {
        var (w, inst, _, approved, _) = await AllocatedDayAsync();
        using var _w = w;
        var code = w.Reload(approved).PickupCode;

        var found = await w.Delivery.FindByCodeAsync(inst.Id, code);
        Assert.True(found.Succeeded, found.Error);
        Assert.True(found.Value!.CanDeliver);
        Assert.Equal("A", found.Value.FullName);

        Assert.True((await w.Delivery.DeliverAsync(inst.Id, approved, "staff")).Succeeded);
        var again = await w.Delivery.DeliverAsync(inst.Id, approved, "staff");
        Assert.False(again.Succeeded);

        var lookupAfter = await w.Delivery.FindByCodeAsync(inst.Id, code);
        Assert.False(lookupAfter.Value!.CanDeliver);
    }

    [Fact]
    public async Task Qr_lookup_accepts_the_prefixed_payload()
    {
        var (w, inst, _, approved, _) = await AllocatedDayAsync();
        using var _w = w;
        var token = w.Reload(approved).QrToken!;

        Assert.True((await w.Delivery.FindByQrAsync(inst.Id, SecureCodes.QrPrefix + token)).Succeeded);
        Assert.True((await w.Delivery.FindByQrAsync(inst.Id, token.ToLowerInvariant())).Succeeded);
        Assert.False((await w.Delivery.FindByQrAsync(inst.Id, "https://evil.example/" + token)).Succeeded);
    }

    [Fact]
    public async Task Other_institutions_cannot_see_or_deliver()
    {
        var (w, _, _, approved, _) = await AllocatedDayAsync();
        using var _w = w;
        var other = w.AddInstitution("Başka Kurum");
        var app = w.Reload(approved);

        Assert.False((await w.Delivery.FindByCodeAsync(other.Id, app.PickupCode)).Succeeded);
        var qr = await w.Delivery.FindByQrAsync(other.Id, app.QrToken);
        Assert.False(qr.Succeeded);
        Assert.Contains("başka bir kuruma", qr.Error);
        Assert.False((await w.Delivery.DeliverAsync(other.Id, approved, "staff")).Succeeded);
    }

    [Fact]
    public async Task Waitlisted_can_be_served_only_while_portions_remain()
    {
        var (w, inst, _, approved, waitlisted) = await AllocatedDayAsync();
        using var _w = w;

        var candidate = await w.Delivery.GetCandidateAsync(inst.Id, waitlisted);
        Assert.True(candidate.Value!.CanDeliver);
        Assert.Contains("gelmeyen 1", candidate.Value.Warning);

        Assert.True((await w.Delivery.DeliverAsync(inst.Id, approved, "staff")).Succeeded);
        var full = await w.Delivery.DeliverAsync(inst.Id, waitlisted, "staff");
        Assert.False(full.Succeeded);
        Assert.Contains("yemek kalmadı", full.Error);
    }

    [Fact]
    public async Task Malformed_codes_are_rejected_without_a_query()
    {
        using var w = new TestWorld();
        var inst = w.AddInstitution();
        foreach (var bad in new[] { null, "", "12345", "1234567", "12a456", " 12 34 " })
            Assert.False((await w.Delivery.FindByCodeAsync(inst.Id, bad)).Succeeded);
    }

    [Fact]
    public async Task Approved_cannot_exceed_capacity_after_waitlisted_delivery()
    {
        var (w, inst, _, approved, waitlisted) = await AllocatedDayAsync();
        using var _w = w;
        Assert.True((await w.Delivery.DeliverAsync(inst.Id, waitlisted, "staff")).Succeeded);
        var result = await w.Delivery.DeliverAsync(inst.Id, approved, "staff");
        Assert.False(result.Succeeded);
        Assert.Contains("yemek kalmadı", result.Error);
        Assert.Equal(1, w.Db.MealApplications.Count(a => a.Status == ApplicationStatus.Delivered));
    }

    [Theory]
    [InlineData(13, 59)]
    [InlineData(15, 0)]
    [InlineData(15, 1)]
    public async Task Delivery_outside_pickup_window_is_refused_without_scheduler(int hour, int minute)
    {
        var (w, inst, _, approved, waitlisted) = await AllocatedDayAsync();
        using var _w = w;
        w.SetLocal(Day1, hour, minute);
        foreach (var id in new[] { approved, waitlisted })
        {
            Assert.False((await w.Delivery.GetCandidateAsync(inst.Id, id)).Value!.CanDeliver);
            Assert.False((await w.Delivery.DeliverAsync(inst.Id, id, "staff")).Succeeded);
        }
        Assert.Empty(w.Db.MealApplications.Where(a => a.Status == ApplicationStatus.Delivered));
    }

    [Fact]
    public async Task Waitlist_requires_order_and_records_a_reason_when_skipping()
    {
        using var w = new TestWorld();
        var inst = w.AddInstitution();
        var day = await w.OpenDayAsync(inst, Day1, 1);
        await w.ApplyAsync(w.AddUser("Approved"), day);
        var first = await w.ApplyAsync(w.AddUser("First"), day);
        var second = await w.ApplyAsync(w.AddUser("Second"), day);
        w.SetLocal(Day1, 14);
        await w.Distribution.ProcessDueAsync();

        Assert.False((await w.Delivery.DeliverAsync(inst.Id, second, "staff")).Succeeded);
        Assert.False((await w.Delivery.SkipWaitlistedAsync(inst.Id, first, " ")).Succeeded);
        var other = w.AddInstitution("Other");
        Assert.False((await w.Delivery.SkipWaitlistedAsync(other.Id, first, "Çağrıldığında gelmedi")).Succeeded);
        Assert.True((await w.Delivery.SkipWaitlistedAsync(inst.Id, first, "Çağrıldığında gelmedi")).Succeeded);
        Assert.Equal(ApplicationStatus.Withdrawn, w.Reload(first).Status);
        Assert.Contains(w.Db.AuditLogs, a => a.Action == AuditActions.WaitlistSkipped
            && a.EntityId == first.ToString() && a.Details == "Çağrıldığında gelmedi");
        Assert.Contains(w.Db.PriorityPasses, p => p.SourceApplicationId == first && p.ExpiredAt == null);
        Assert.True((await w.Delivery.DeliverAsync(inst.Id, second, "staff")).Succeeded);
    }

    [Fact]
    public async Task Waitlist_ignores_people_with_an_active_application_elsewhere()
    {
        using var w = new TestWorld();
        var inst = w.AddInstitution();
        var other = w.AddInstitution("Other");
        var day = await w.OpenDayAsync(inst, Day1, 1);
        var otherDay = await w.OpenDayAsync(other, Day1, 1);
        await w.ApplyAsync(w.AddUser("Approved"), day);
        var firstUser = w.AddUser("First");
        await w.ApplyAsync(firstUser, day);
        var second = await w.ApplyAsync(w.AddUser("Second"), day);
        w.SetLocal(Day1, 13);
        await w.Distribution.ProcessDueAsync();
        // Simulate the active application at a second institution.
        w.Db.MealApplications.Add(new MealApplication
        {
            ApplicantId = firstUser.Id,
            DistributionDayId = otherDay,
            DistributionDate = Day1,
            Status = ApplicationStatus.Approved,
            CreatedAt = w.Clock.UtcNow,
            StatusChangedAt = w.Clock.UtcNow
        });
        await w.Db.SaveChangesAsync();
        w.SetLocal(Day1, 14);
        Assert.True((await w.Delivery.DeliverAsync(inst.Id, second, "staff")).Succeeded);
    }

    [Fact]
    public async Task Skipping_is_refused_outside_pickup_and_for_approved_people()
    {
        var (w, inst, _, approved, waitlisted) = await AllocatedDayAsync();
        using var _w = w;
        Assert.False((await w.Delivery.SkipWaitlistedAsync(inst.Id, approved, "Gelmedi")).Succeeded);
        w.SetLocal(Day1, 15);
        Assert.False((await w.Delivery.SkipWaitlistedAsync(inst.Id, waitlisted, "Gelmedi")).Succeeded);
        Assert.Equal(ApplicationStatus.Waitlisted, w.Reload(waitlisted).Status);
    }

    [Fact]
    public async Task Delivery_is_refused_after_the_day_is_completed()
    {
        var (w, inst, _, approved, _) = await AllocatedDayAsync();
        using var _w = w;
        w.SetLocal(Day1, 15, 0);
        await w.Distribution.ProcessDueAsync();

        var result = await w.Delivery.DeliverAsync(inst.Id, approved, "staff");
        Assert.False(result.Succeeded);
        Assert.Equal(ApplicationStatus.NoShow, w.Reload(approved).Status);
    }
}
