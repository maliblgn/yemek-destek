using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Services;

namespace YemekDestek.Tests;

public class PreApplicationTests
{
    private static DayInput Input(int? capacity) => new(TestWorld.Day1, capacity, new(12, 0), new(13, 0), new(14, 0), new(15, 0), null);

    [Fact]
    public async Task Unknown_capacity_collects_applications_but_never_allocates_or_issues_codes()
    {
        using var w = new TestWorld(); var inst = w.AddInstitution();
        var day = (await w.Distribution.CreateAsync(inst.Id, Input(null), null)).Value;
        var app = await w.ApplyAsync(w.AddUser("A"), day);
        Assert.Null((await w.Applications.GetQueueInfoAsync(app))!.WithinCapacity);
        Assert.False((await w.Distribution.CloseEarlyAsync(day, inst.Id)).Succeeded);
        w.SetLocal(TestWorld.Day1, 13);
        await w.Distribution.ProcessDueAsync();
        Assert.False(await w.Distribution.AllocateAsync(day));
        var pending = w.Reload(app);
        Assert.Equal(ApplicationStatus.Pending, pending.Status);
        Assert.Null(pending.QrToken); Assert.Null(pending.PickupCode);
        Assert.Equal(DistributionPhase.AwaitingCapacity, w.Distribution.GetPhase(await w.Db.DistributionDays.SingleAsync()));
        Assert.False((await w.Applications.ApplyAsync(w.AddUser("Late").Id, day)).Succeeded);
    }

    [Fact]
    public async Task Late_capacity_confirmation_allocates_once_and_preserves_priority()
    {
        using var w = new TestWorld(); var inst = w.AddInstitution();
        var day = (await w.Distribution.CreateAsync(inst.Id, Input(null), null)).Value;
        var first = await w.ApplyAsync(w.AddUser("First"), day);
        var priorityUser = w.AddUser("Priority");
        w.Db.PriorityPasses.Add(new PriorityPass { ApplicantId = priorityUser.Id, InstitutionId = inst.Id, SourceDate = TestWorld.Day1.AddDays(-1), OriginalPosition = 1, CreatedAt = w.Clock.UtcNow });
        await w.Db.SaveChangesAsync();
        var second = await w.ApplyAsync(priorityUser, day);
        w.SetLocal(TestWorld.Day1, 13, 30);
        Assert.True((await w.Distribution.SetCapacityAsync(day, inst.Id, 1)).Succeeded);
        Assert.Equal(ApplicationStatus.Approved, w.Reload(second).Status);
        Assert.Equal(ApplicationStatus.Waitlisted, w.Reload(first).Status);
        Assert.False((await w.Distribution.SetCapacityAsync(day, inst.Id, 2)).Succeeded);
        Assert.False(await w.Distribution.AllocateAsync(day));
    }

    [Fact]
    public async Task Confirming_before_close_keeps_the_application_window_open()
    {
        using var w = new TestWorld(); var inst = w.AddInstitution();
        var day = (await w.Distribution.CreateAsync(inst.Id, Input(null), null)).Value;
        var app = await w.ApplyAsync(w.AddUser("A"), day);
        Assert.True((await w.Distribution.SetCapacityAsync(day, inst.Id, 5)).Succeeded);
        Assert.Equal(ApplicationStatus.Pending, w.Reload(app).Status);
        Assert.True((await w.Applications.GetQueueInfoAsync(app))!.WithinCapacity);
        w.SetLocal(TestWorld.Day1, 13);
        await w.Distribution.ProcessDueAsync();
        Assert.Equal(ApplicationStatus.Approved, w.Reload(app).Status);
    }

    [Fact]
    public async Task Unconfirmed_distribution_expires_without_creating_no_shows()
    {
        using var w = new TestWorld(); var inst = w.AddInstitution();
        var day = (await w.Distribution.CreateAsync(inst.Id, Input(null), null)).Value;
        var app = await w.ApplyAsync(w.AddUser("A"), day);
        var other = w.AddInstitution("Other");
        Assert.False((await w.Distribution.SetCapacityAsync(day, other.Id, 5)).Succeeded);
        Assert.False((await w.Distribution.SetCapacityAsync(day, inst.Id, 0)).Succeeded);
        w.SetLocal(TestWorld.Day1, 15);
        Assert.False((await w.Distribution.SetCapacityAsync(day, inst.Id, 5)).Succeeded);
        await w.Distribution.ProcessDueAsync();
        Assert.Equal(ApplicationStatus.Cancelled, w.Reload(app).Status);
        Assert.Equal(DistributionStatus.Cancelled, (await w.Db.DistributionDays.SingleAsync()).Status);
    }
}
