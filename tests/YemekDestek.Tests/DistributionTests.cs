using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Domain;

namespace YemekDestek.Tests;

public class DistributionTests
{
    private static readonly DateOnly Day1 = TestWorld.Day1;
    private static readonly DateOnly Day2 = Day1.AddDays(1);

    [Fact]
    public async Task Allocation_approves_first_come_up_to_capacity_and_waitlists_the_rest()
    {
        using var w = new TestWorld();
        var inst = w.AddInstitution();
        var (a, b, c) = (w.AddUser("A"), w.AddUser("B"), w.AddUser("C"));
        var day = await w.OpenDayAsync(inst, Day1, capacity: 2);

        var appA = await w.ApplyAsync(a, day);
        var appB = await w.ApplyAsync(b, day);
        var appC = await w.ApplyAsync(c, day);

        w.SetLocal(Day1, 13, 0);
        Assert.True(await w.Distribution.AllocateAsync(day));

        var (ra, rb, rc) = (w.Reload(appA), w.Reload(appB), w.Reload(appC));
        Assert.Equal(ApplicationStatus.Approved, ra.Status);
        Assert.Equal(ApplicationStatus.Approved, rb.Status);
        Assert.Equal(ApplicationStatus.Waitlisted, rc.Status);
        Assert.Equal([1, 2, 3], new[] { ra.QueuePosition, rb.QueuePosition, rc.QueuePosition });

        Assert.Matches("^[0-9]{6}$", ra.PickupCode);
        Assert.NotEqual(ra.PickupCode, rb.PickupCode);
        Assert.NotEqual(ra.QrToken, rb.QrToken);
        Assert.Null(rc.PickupCode);

        var pass = await w.Db.PriorityPasses.SingleAsync();
        Assert.Equal(c.Id, pass.ApplicantId);
        Assert.Equal(1, pass.OriginalPosition);
    }

    [Fact]
    public async Task Allocation_does_not_run_before_the_window_closes_and_runs_only_once()
    {
        using var w = new TestWorld();
        var inst = w.AddInstitution();
        var day = await w.OpenDayAsync(inst, Day1, 1);
        var app = await w.ApplyAsync(w.AddUser("A"), day);

        Assert.False(await w.Distribution.AllocateAsync(day));
        Assert.Equal(ApplicationStatus.Pending, w.Reload(app).Status);

        w.SetLocal(Day1, 13, 0);
        Assert.True(await w.Distribution.AllocateAsync(day));
        var code = w.Reload(app).PickupCode;

        Assert.False(await w.Distribution.AllocateAsync(day));
        Assert.Equal(code, w.Reload(app).PickupCode);
    }

    [Fact]
    public async Task Waitlisted_person_goes_first_at_the_next_distribution_even_when_applying_last()
    {
        using var w = new TestWorld();
        var inst = w.AddInstitution();
        var (a, b, c) = (w.AddUser("A"), w.AddUser("B"), w.AddUser("C"));

        var day1 = await w.OpenDayAsync(inst, Day1, 1);
        await w.ApplyAsync(a, day1);
        await w.ApplyAsync(b, day1);
        w.SetLocal(Day1, 13, 0);
        await w.Distribution.AllocateAsync(day1);

        w.SetLocal(Day2, 12, 0);
        var day2 = await w.OpenDayAsync(inst, Day2, 1);
        var a2 = await w.ApplyAsync(a, day2);
        var c2 = await w.ApplyAsync(c, day2);
        var b2 = await w.ApplyAsync(b, day2);

        Assert.True(w.Reload(b2).HasPriority);
        Assert.Equal(1, (await w.Applications.GetQueueInfoAsync(b2))!.Position);

        w.SetLocal(Day2, 13, 0);
        await w.Distribution.AllocateAsync(day2);

        Assert.Equal(ApplicationStatus.Approved, w.Reload(b2).Status);
        Assert.Equal(ApplicationStatus.Waitlisted, w.Reload(a2).Status);
        Assert.Equal(ApplicationStatus.Waitlisted, w.Reload(c2).Status);
        Assert.NotNull((await w.Db.PriorityPasses.SingleAsync(p => p.SourceDistributionDayId == day1)).UsedOnApplicationId);
    }

    [Fact]
    public async Task Priority_holders_keep_their_previous_waitlist_order()
    {
        using var w = new TestWorld();
        var inst = w.AddInstitution();
        var users = Enumerable.Range(0, 4).Select(i => w.AddUser("U" + i)).ToList();

        var day1 = await w.OpenDayAsync(inst, Day1, 1);
        foreach (var u in users) await w.ApplyAsync(u, day1);   // U0 approved, U1..U3 waitlisted in that order
        w.SetLocal(Day1, 13, 0);
        await w.Distribution.AllocateAsync(day1);

        w.SetLocal(Day2, 12, 0);
        var day2 = await w.OpenDayAsync(inst, Day2, 2);
        var u3 = await w.ApplyAsync(users[3], day2);
        var u1 = await w.ApplyAsync(users[1], day2);
        var u2 = await w.ApplyAsync(users[2], day2);

        w.SetLocal(Day2, 13, 0);
        await w.Distribution.AllocateAsync(day2);

        Assert.Equal(1, w.Reload(u1).QueuePosition);
        Assert.Equal(2, w.Reload(u2).QueuePosition);
        Assert.Equal(3, w.Reload(u3).QueuePosition);
        Assert.Equal(ApplicationStatus.Waitlisted, w.Reload(u3).Status);
    }

    [Fact]
    public async Task Unused_priority_lapses_after_the_next_distribution()
    {
        using var w = new TestWorld();
        var inst = w.AddInstitution();
        var (a, b) = (w.AddUser("A"), w.AddUser("B"));

        var day1 = await w.OpenDayAsync(inst, Day1, 1);
        await w.ApplyAsync(a, day1);
        await w.ApplyAsync(b, day1);
        w.SetLocal(Day1, 13, 0);
        await w.Distribution.AllocateAsync(day1);

        // B skips day 2.
        w.SetLocal(Day2, 12, 0);
        var day2 = await w.OpenDayAsync(inst, Day2, 1);
        await w.ApplyAsync(a, day2);
        w.SetLocal(Day2, 13, 0);
        await w.Distribution.AllocateAsync(day2);

        var pass = await w.Db.PriorityPasses.AsNoTracking().SingleAsync(p => p.ApplicantId == b.Id);
        Assert.NotNull(pass.ExpiredAt);
        Assert.Equal(day2, pass.ExpiredByDistributionDayId);

        var day3Date = Day2.AddDays(1);
        w.SetLocal(day3Date, 12, 0);
        var day3 = await w.OpenDayAsync(inst, day3Date, 1);
        var b3 = await w.ApplyAsync(b, day3);
        Assert.False(w.Reload(b3).HasPriority);
    }

    [Fact]
    public async Task Priority_is_per_institution()
    {
        using var w = new TestWorld();
        var (x, y) = (w.AddInstitution("X"), w.AddInstitution("Y"));
        var (a, b) = (w.AddUser("A"), w.AddUser("B"));

        var dx = await w.OpenDayAsync(x, Day1, 1);
        await w.ApplyAsync(a, dx);
        await w.ApplyAsync(b, dx);
        w.SetLocal(Day1, 13, 0);
        await w.Distribution.AllocateAsync(dx);

        w.SetLocal(Day2, 12, 0);
        var dy = await w.OpenDayAsync(y, Day2, 1);
        var by = await w.ApplyAsync(b, dy);
        Assert.False(w.Reload(by).HasPriority);
    }

    [Fact]
    public async Task One_active_application_per_date_across_institutions()
    {
        using var w = new TestWorld();
        var (x, y) = (w.AddInstitution("X"), w.AddInstitution("Y"));
        var a = w.AddUser("A");
        var dx = await w.OpenDayAsync(x, Day1, 5);
        var dy = await w.OpenDayAsync(y, Day1, 5);

        await w.ApplyAsync(a, dx);
        var second = await w.Applications.ApplyAsync(a.Id, dy);
        Assert.False(second.Succeeded);
        Assert.Contains("X", second.Error);

        var again = await w.Applications.ApplyAsync(a.Id, dx);
        Assert.False(again.Succeeded);
    }

    [Fact]
    public async Task Withdrawing_while_open_allows_reapplying_at_the_back_of_the_queue()
    {
        using var w = new TestWorld();
        var inst = w.AddInstitution();
        var (a, b) = (w.AddUser("A"), w.AddUser("B"));
        var day = await w.OpenDayAsync(inst, Day1, 5);

        var first = await w.ApplyAsync(a, day);
        await w.ApplyAsync(b, day);
        Assert.True((await w.Applications.WithdrawAsync(a.Id, first)).Succeeded);
        Assert.Equal(ApplicationStatus.Withdrawn, w.Reload(first).Status);

        var second = await w.ApplyAsync(a, day);
        Assert.Equal(2, (await w.Applications.GetQueueInfoAsync(second))!.Position);
    }

    [Fact]
    public async Task Waitlisted_person_may_try_another_institution_the_same_day()
    {
        using var w = new TestWorld();
        var (x, y) = (w.AddInstitution("X"), w.AddInstitution("Y"));
        var (a, b) = (w.AddUser("A"), w.AddUser("B"));

        var dx = await w.OpenDayAsync(x, Day1, 1);
        await w.ApplyAsync(a, dx);
        await w.ApplyAsync(b, dx);
        w.SetLocal(Day1, 13, 0);
        await w.Distribution.AllocateAsync(dx);

        var dy = (await w.Distribution.CreateAsync(y.Id,
            new(Day1, 3, new TimeOnly(13, 0), new TimeOnly(14, 0), new TimeOnly(15, 0), new TimeOnly(16, 0), null), null)).Value;
        var result = await w.Applications.ApplyAsync(b.Id, dy);
        Assert.True(result.Succeeded, result.Error);
    }

    [Fact]
    public async Task Applying_outside_the_window_is_rejected()
    {
        using var w = new TestWorld();
        var inst = w.AddInstitution();
        var day = await w.OpenDayAsync(inst, Day1, 5);
        var a = w.AddUser("A");

        w.SetLocal(Day1, 11, 59);
        Assert.False((await w.Applications.ApplyAsync(a.Id, day)).Succeeded);
        w.SetLocal(Day1, 13, 0);
        Assert.False((await w.Applications.ApplyAsync(a.Id, day)).Succeeded);
    }

    [Fact]
    public async Task Suspended_user_cannot_apply()
    {
        using var w = new TestWorld();
        var inst = w.AddInstitution();
        var day = await w.OpenDayAsync(inst, Day1, 5);
        var a = w.AddUser("A");
        a.IsSuspended = true;
        await w.Db.SaveChangesAsync();

        Assert.False((await w.Applications.ApplyAsync(a.Id, day)).Succeeded);
    }

    [Fact]
    public async Task Cancelling_a_day_restores_priority_spent_on_it_and_lapsed_by_it()
    {
        using var w = new TestWorld();
        var inst = w.AddInstitution();
        var (a, b, c) = (w.AddUser("A"), w.AddUser("B"), w.AddUser("C"));

        var day1 = await w.OpenDayAsync(inst, Day1, 1);
        await w.ApplyAsync(a, day1);
        await w.ApplyAsync(b, day1);
        await w.ApplyAsync(c, day1);
        w.SetLocal(Day1, 13, 0);
        await w.Distribution.AllocateAsync(day1);   // B and C hold passes

        w.SetLocal(Day2, 12, 0);
        var day2 = await w.OpenDayAsync(inst, Day2, 1);
        await w.ApplyAsync(b, day2);                // B spends the pass; C does not apply
        w.SetLocal(Day2, 13, 0);
        await w.Distribution.AllocateAsync(day2);   // C's pass lapses

        Assert.True((await w.Distribution.CancelAsync(day2, inst.Id, "Yemek çıkmadı")).Succeeded);

        w.Db.ChangeTracker.Clear();
        var passes = await w.Db.PriorityPasses.Where(p => p.SourceDistributionDayId == day1).ToListAsync();
        Assert.All(passes, p => Assert.True(p.UsedOnApplicationId is null && p.ExpiredAt is null));
        Assert.Empty(await w.Db.PriorityPasses.Where(p => p.SourceDistributionDayId == day2).ToListAsync());
        Assert.All(await w.Db.MealApplications.Where(x => x.DistributionDayId == day2).ToListAsync(),
            x => Assert.Equal(ApplicationStatus.Cancelled, x.Status));
    }

    [Fact]
    public async Task Completion_marks_uncollected_meals_as_no_show()
    {
        using var w = new TestWorld();
        var inst = w.AddInstitution();
        var day = await w.OpenDayAsync(inst, Day1, 2);
        var a = await w.ApplyAsync(w.AddUser("A"), day);
        var b = await w.ApplyAsync(w.AddUser("B"), day);

        w.SetLocal(Day1, 14, 30);
        await w.Distribution.ProcessDueAsync();
        Assert.True((await w.Delivery.DeliverAsync(inst.Id, a, "staff")).Succeeded);

        w.SetLocal(Day1, 14, 59);
        Assert.False(await w.Distribution.CompleteAsync(day));
        w.SetLocal(Day1, 15, 0);
        await w.Distribution.ProcessDueAsync();

        Assert.Equal(ApplicationStatus.Delivered, w.Reload(a).Status);
        Assert.Equal(ApplicationStatus.NoShow, w.Reload(b).Status);
        Assert.Equal(DistributionStatus.Completed, (await w.Db.DistributionDays.AsNoTracking().SingleAsync()).Status);
    }

    [Fact]
    public async Task Day_validation_rejects_bad_windows()
    {
        using var w = new TestWorld();
        var inst = w.AddInstitution();
        async Task<bool> Create(TimeOnly o, TimeOnly c, TimeOnly ps, TimeOnly pe, int cap = 5, DateOnly? date = null) =>
            (await w.Distribution.CreateAsync(inst.Id, new(date ?? Day1.AddDays(1), cap, o, c, ps, pe, null), null)).Succeeded;

        Assert.False(await Create(new(18, 0), new(17, 0), new(19, 0), new(20, 0)));
        Assert.False(await Create(new(17, 0), new(18, 0), new(17, 30), new(20, 0)));
        Assert.False(await Create(new(17, 0), new(18, 0), new(19, 0), new(19, 0)));
        Assert.False(await Create(new(17, 0), new(18, 0), new(19, 0), new(20, 0), cap: 0));
        Assert.False(await Create(new(17, 0), new(18, 0), new(19, 0), new(20, 0), date: Day1.AddDays(-1)));
        Assert.False(await Create(new(8, 0), new(9, 0), new(10, 0), new(11, 0), date: Day1));   // window already over
        Assert.True(await Create(new(17, 0), new(18, 0), new(18, 0), new(20, 0)));
        Assert.False(await Create(new(17, 0), new(18, 0), new(19, 0), new(20, 0)));            // duplicate date
    }
    [Fact]
    public async Task Early_close_allocates_once_and_rejects_repeated_close()
    {
        using var w = new TestWorld();
        var inst = w.AddInstitution();
        var day = await w.OpenDayAsync(inst, Day1, 1);
        var id = await w.ApplyAsync(w.AddUser("Early"), day);
        Assert.True((await w.Distribution.CloseEarlyAsync(day, inst.Id)).Succeeded);
        Assert.Equal(ApplicationStatus.Approved, w.Reload(id).Status);
        Assert.False((await w.Distribution.CloseEarlyAsync(day, inst.Id)).Succeeded);
    }
}

