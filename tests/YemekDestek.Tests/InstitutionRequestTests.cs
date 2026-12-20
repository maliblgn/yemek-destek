using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Services;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Tests;

public class InstitutionRequestTests
{
    private static InstitutionRequestViewModel Valid() => new()
    {
        Name = "Test Yemekhanesi",
        Type = InstitutionType.Cafeteria,
        Address = "Test adresi",
        City = "Konya",
        District = "Selçuklu",
        ContactName = "Test Yetkili",
        ContactPhone = "5551234567",
        ContactEmail = "test@example.test",
        Consent = true
    };
    private static InstitutionRequestService Service(TestWorld w) => new(w.Db, w.Clock, new AuditService(w.Db, new HttpContextAccessor(), w.Clock));

    [Fact]
    public async Task Submission_stays_pending_without_creating_institution_or_staff()
    {
        using var w = new TestWorld();
        Assert.True((await Service(w).SubmitAsync(Valid())).Succeeded);
        var request = await w.Db.InstitutionRequests.SingleAsync();
        Assert.Equal(InstitutionRequestStatus.Pending, request.Status);
        Assert.Equal("+905551234567", request.ContactPhone);
        Assert.NotEmpty(request.ConsentVersion);
        Assert.Empty(w.Db.Institutions);
        Assert.Empty(w.Db.Users);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 123)]
    public async Task Missing_consent_and_invalid_types_are_rejected(bool consent, int type)
    {
        using var w = new TestWorld();
        var model = Valid(); model.Consent = consent; model.Type = (InstitutionType)type;
        Assert.False((await Service(w).SubmitAsync(model)).Succeeded);
        Assert.Empty(w.Db.InstitutionRequests);
    }

    [Fact]
    public async Task Duplicate_pending_name_is_refused()
    {
        using var w = new TestWorld(); var service = Service(w);
        Assert.True((await service.SubmitAsync(Valid())).Succeeded);
        var second = Valid(); second.Name = "  test yemekhanesi  ";
        Assert.False((await service.SubmitAsync(second)).Succeeded);
        Assert.Single(w.Db.InstitutionRequests);
    }

    [Fact]
    public async Task Approval_creates_one_institution_and_cannot_be_repeated()
    {
        using var w = new TestWorld(); var service = Service(w);
        await service.SubmitAsync(Valid()); var request = await w.Db.InstitutionRequests.SingleAsync();
        Assert.True((await service.ReviewAsync(request.Id, true, null, "admin")).Succeeded);
        Assert.False((await service.ReviewAsync(request.Id, true, null, "admin2")).Succeeded);
        w.Db.ChangeTracker.Clear();
        request = await w.Db.InstitutionRequests.SingleAsync();
        Assert.Equal(InstitutionRequestStatus.Approved, request.Status);
        Assert.Equal("admin", request.ReviewedById);
        Assert.Equal((await w.Db.Institutions.SingleAsync()).Id, request.InstitutionId);
        Assert.Single(w.Db.AuditLogs.Where(a => a.Action == "institution_request.approved"));
        Assert.Empty(w.Db.Users);
    }

    [Fact]
    public async Task Rejection_requires_reason_and_never_creates_institution()
    {
        using var w = new TestWorld(); var service = Service(w);
        await service.SubmitAsync(Valid()); var id = (await w.Db.InstitutionRequests.SingleAsync()).Id;
        Assert.False((await service.ReviewAsync(id, false, " ", "admin")).Succeeded);
        Assert.True((await service.ReviewAsync(id, false, "Bilgiler doğrulanamadı", "admin")).Succeeded);
        Assert.Empty(w.Db.Institutions);
        Assert.Equal(InstitutionRequestStatus.Rejected, (await w.Db.InstitutionRequests.SingleAsync()).Status);
        Assert.False((await service.ReviewAsync(id, true, null, "admin")).Succeeded);
    }

    [Fact]
    public async Task Approval_conflict_rolls_back_pending_state()
    {
        using var w = new TestWorld(); var service = Service(w);
        await service.SubmitAsync(Valid()); var id = (await w.Db.InstitutionRequests.SingleAsync()).Id;
        w.AddInstitution(Valid().Name);
        Assert.False((await service.ReviewAsync(id, true, null, "admin")).Succeeded);
        w.Db.ChangeTracker.Clear();
        Assert.Equal(InstitutionRequestStatus.Pending, (await w.Db.InstitutionRequests.SingleAsync()).Status);
        Assert.Single(w.Db.Institutions);
        Assert.Empty(w.Db.AuditLogs);
    }
}
