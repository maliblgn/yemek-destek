using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Services;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Tests;

public class SqlServerInstitutionRequestTests
{
    [SqlServerTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Competing_reviewers_can_process_a_request_only_once(bool secondApproves)
    {
        using var w = new TestWorld(Environment.GetEnvironmentVariable("YEMEK_TEST_SQLSERVER"));
        var service = new InstitutionRequestService(w.Db, w.Clock, new AuditService(w.Db, new HttpContextAccessor(), w.Clock));
        Assert.True((await service.SubmitAsync(new InstitutionRequestViewModel
        {
            Name = "Concurrent Institution",
            Address = "Address",
            City = "Konya",
            District = "Meram",
            ContactName = "Contact Person",
            ContactPhone = "5551234567",
            Consent = true
        })).Succeeded);
        var id = (await w.Db.InstitutionRequests.SingleAsync()).Id;
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(w.Db.Database.GetConnectionString()).Options;
        using var db1 = new AppDbContext(options);
        using var db2 = new AppDbContext(options);
        var first = new InstitutionRequestService(db1, w.Clock, new AuditService(db1, new HttpContextAccessor(), w.Clock));
        var second = new InstitutionRequestService(db2, w.Clock, new AuditService(db2, new HttpContextAccessor(), w.Clock));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = new[] {
            Task.Run(async () => { await gate.Task; return await first.ReviewAsync(id,true,null,"admin1"); }),
            Task.Run(async () => { await gate.Task; return await second.ReviewAsync(id,secondApproves,"Verified review","admin2"); })
        };
        gate.SetResult();
        var results = await Task.WhenAll(tasks);
        Assert.Single(results, r => r.Succeeded);
        w.Db.ChangeTracker.Clear();
        var request = await w.Db.InstitutionRequests.SingleAsync();
        Assert.NotEqual(InstitutionRequestStatus.Pending, request.Status);
        Assert.Equal(request.Status == InstitutionRequestStatus.Approved ? 1 : 0, await w.Db.Institutions.CountAsync());
        Assert.Equal(1, await w.Db.AuditLogs.CountAsync(a => a.Action.StartsWith("institution_request.")));
    }
}
