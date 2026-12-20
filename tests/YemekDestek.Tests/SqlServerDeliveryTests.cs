using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Services;

namespace YemekDestek.Tests;

public sealed class SqlServerTheoryAttribute : TheoryAttribute
{
    public SqlServerTheoryAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("YEMEK_TEST_SQLSERVER")))
            Skip = "Set YEMEK_TEST_SQLSERVER to run real SQL Server concurrency tests.";
    }
}

public class SqlServerDeliveryTests
{
    [SqlServerTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Stale_context_cannot_withdraw_a_delivered_meal_or_deliver_a_withdrawn_one(bool deliverFirst)
    {
        using var w = new TestWorld(Environment.GetEnvironmentVariable("YEMEK_TEST_SQLSERVER"));
        var inst = w.AddInstitution();
        var day = await w.OpenDayAsync(inst, TestWorld.Day1, 1);
        var user = w.AddUser("Applicant");
        var id = await w.ApplyAsync(user, day);
        w.SetLocal(TestWorld.Day1, 14);
        await w.Distribution.ProcessDueAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(w.Db.Database.GetConnectionString()).Options;
        using var db = new AppDbContext(options);
        await db.MealApplications.Include(a => a.DistributionDay).SingleAsync(a => a.Id == id);
        var audit = new AuditService(db, new HttpContextAccessor(), w.Clock);
        if (deliverFirst)
        {
            Assert.True((await w.Delivery.DeliverAsync(inst.Id, id, "staff")).Succeeded);
            Assert.False((await new ApplicationService(db, w.Clock, audit).WithdrawAsync(user.Id, id)).Succeeded);
            Assert.Equal(ApplicationStatus.Delivered, w.Reload(id).Status);
        }
        else
        {
            Assert.True((await w.Applications.WithdrawAsync(user.Id, id)).Succeeded);
            Assert.False((await new DeliveryService(db, w.Clock, audit).DeliverAsync(inst.Id, id, "staff")).Succeeded);
            Assert.Equal(ApplicationStatus.Withdrawn, w.Reload(id).Status);
        }
    }

    [SqlServerTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Concurrent_deliveries_cannot_duplicate_or_exceed_capacity(bool sameApplication)
    {
        using var w = new TestWorld(Environment.GetEnvironmentVariable("YEMEK_TEST_SQLSERVER"));
        var inst = w.AddInstitution();
        var day = await w.OpenDayAsync(inst, TestWorld.Day1, 1);
        var first = await w.ApplyAsync(w.AddUser("First"), day);
        var second = await w.ApplyAsync(w.AddUser("Second"), day);
        w.SetLocal(TestWorld.Day1, 14);
        await w.Distribution.ProcessDueAsync();
        // Two approved claims for the final portion also covers the historical
        // state left after a waitlisted person consumed an approved person's meal.
        w.Reload(second).Status = ApplicationStatus.Approved;
        await w.Db.SaveChangesAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(w.Db.Database.GetConnectionString()).Options;
        using var db1 = new AppDbContext(options);
        using var db2 = new AppDbContext(options);
        var delivery1 = new DeliveryService(db1, w.Clock, new AuditService(db1, new HttpContextAccessor(), w.Clock));
        var delivery2 = new DeliveryService(db2, w.Clock, new AuditService(db2, new HttpContextAccessor(), w.Clock));
        // Populate both contexts before competing: Deliver must not trust a lookup snapshot.
        await delivery1.GetCandidateAsync(inst.Id, first);
        await delivery2.GetCandidateAsync(inst.Id, sameApplication ? first : second);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = new[]
        {
            Task.Run(async () => { await gate.Task; return await delivery1.DeliverAsync(inst.Id, first, "staff1"); }),
            Task.Run(async () => { await gate.Task; return await delivery2.DeliverAsync(inst.Id, sameApplication ? first : second, "staff2"); })
        };
        gate.SetResult();
        var results = await Task.WhenAll(tasks);
        Assert.Single(results, r => r.Succeeded);
        Assert.Equal(1, await w.Db.MealApplications.CountAsync(a => a.Status == ApplicationStatus.Delivered));
        Assert.Equal(1, await w.Db.AuditLogs.CountAsync(a => a.Action == AuditActions.Delivered));
    }
    [SqlServerTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Cancellation_and_delivery_cannot_both_succeed(bool preload)
    {
        using var w = new TestWorld(Environment.GetEnvironmentVariable("YEMEK_TEST_SQLSERVER"));
        var inst = w.AddInstitution();
        var day = await w.OpenDayAsync(inst, TestWorld.Day1, 1);
        var id = await w.ApplyAsync(w.AddUser("Applicant"), day);
        w.SetLocal(TestWorld.Day1, 14);
        await w.Distribution.ProcessDueAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(w.Db.Database.GetConnectionString()).Options;
        using var db = new AppDbContext(options);
        if (preload) await db.DistributionDays.SingleAsync(d => d.Id == day);
        var audit = new AuditService(db, new HttpContextAccessor(), w.Clock);
        var notifications = new NotificationService(db, new NullSmsSender(Microsoft.Extensions.Logging.Abstractions.NullLogger<NullSmsSender>.Instance), w.Clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<NotificationService>.Instance);
        var distribution = new DistributionService(db, w.Clock, notifications, audit, Microsoft.Extensions.Logging.Abstractions.NullLogger<DistributionService>.Instance);
        var results = await Task.WhenAll(
            Task.Run(() => distribution.CancelAsync(day, inst.Id, "Test iptali")),
            Task.Run(() => w.Delivery.DeliverAsync(inst.Id, id, "staff")));
        Assert.Single(results, r => r.Succeeded);
        var status = await db.DistributionDays.AsNoTracking().Where(d => d.Id == day).Select(d => d.Status).SingleAsync();
        Assert.False(status == DistributionStatus.Cancelled && w.Reload(id).Status == ApplicationStatus.Delivered);
    }
}

