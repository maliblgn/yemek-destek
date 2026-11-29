using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;

namespace YemekDestek.Web.Services;

public record QueueInfo(int Position, int Capacity, int TotalApplicants)
{
    public bool? WithinCapacity => Capacity > 0 ? Position <= Capacity : null;
}

/// <summary>Applying for a meal and withdrawing, for applicants themselves and for staff at the counter.</summary>
public class ApplicationService(AppDbContext db, TimeProvider clock, AuditService audit)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<ServiceResult<int>> ApplyAsync(string applicantId, int dayId, string? staffId = null)
    {
        var applicant = await db.Users.FirstOrDefaultAsync(u => u.Id == applicantId);
        if (applicant is null || applicant.AnonymizedAt is not null) return ServiceResult<int>.Fail("Kullanıcı bulunamadı.");
        if (applicant.IsSuspended) return ServiceResult<int>.Fail("Hesabınız askıya alınmış. Lütfen kurum görevlisiyle görüşün.");

        await using var tx = await db.Database.BeginTransactionAsync();
        // Serialise against allocation and capacity confirmation before validating the window.
        await db.DistributionDays.Where(d => d.Id == dayId)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Capacity, d => d.Capacity));
        var day = await db.DistributionDays.Include(d => d.Institution).FirstOrDefaultAsync(d => d.Id == dayId);
        if (day is null || !day.Institution.IsActive) return ServiceResult<int>.Fail("Dağıtım bulunamadı.");
        await db.Entry(day).ReloadAsync();
        if (DistributionService.GetPhase(day, Now) != DistributionPhase.Accepting)
            return ServiceResult<int>.Fail("Bu dağıtım şu anda başvuruya açık değil.");

        var existing = await db.MealApplications
            .Where(a => a.ApplicantId == applicantId && a.DistributionDate == day.Date
                && a.Status != ApplicationStatus.Withdrawn && a.Status != ApplicationStatus.Cancelled && a.Status != ApplicationStatus.Waitlisted)
            .Select(a => a.DistributionDay.Institution.Name)
            .FirstOrDefaultAsync();
        if (existing is not null)
            return ServiceResult<int>.Fail($"Bu gün için {existing} kurumunda zaten aktif bir başvurunuz var. Günde yalnızca bir başvuru yapılabilir.");

        var pass = await db.PriorityPasses
            .Where(p => p.ApplicantId == applicantId && p.InstitutionId == day.InstitutionId
                && p.UsedOnApplicationId == null && p.ExpiredAt == null && p.SourceDate < day.Date)
            .OrderBy(p => p.SourceDate)
            .FirstOrDefaultAsync();

        var now = Now;
        var application = new MealApplication
        {
            DistributionDayId = day.Id,
            DistributionDate = day.Date,
            ApplicantId = applicantId,
            CreatedAt = now,
            StatusChangedAt = now,
            Status = ApplicationStatus.Pending,
            HasPriority = pass is not null,
            PriorityRank = pass?.OriginalPosition,
            CreatedByStaffId = staffId
        };
        db.MealApplications.Add(application);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return ServiceResult<int>.Fail("Bu gün için zaten aktif bir başvurunuz var.");
        }

        if (pass is not null) pass.UsedOnApplicationId = application.Id;
        if (staffId is not null) audit.Add(AuditActions.ApplicationByStaff, nameof(MealApplication), application.Id);
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        return ServiceResult<int>.Ok(application.Id);
    }

    public async Task<ServiceResult> WithdrawAsync(string applicantId, int applicationId)
    {
        var dayId = await db.MealApplications
            .Where(a => a.Id == applicationId && a.ApplicantId == applicantId)
            .Select(a => (int?)a.DistributionDayId).FirstOrDefaultAsync();
        if (dayId is null) return ServiceResult.Fail("Başvuru bulunamadı.");

        await using var tx = await db.Database.BeginTransactionAsync();
        // Share the delivery lock so a stale withdrawal cannot undo a completed hand-over.
        await db.DistributionDays.Where(d => d.Id == dayId)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Capacity, d => d.Capacity));
        var application = await db.MealApplications.Include(a => a.DistributionDay)
            .FirstOrDefaultAsync(a => a.Id == applicationId && a.ApplicantId == applicantId);
        if (application is null) return ServiceResult.Fail("Başvuru bulunamadı.");
        await db.Entry(application).ReloadAsync();
        await db.Entry(application.DistributionDay).ReloadAsync();

        var phase = DistributionService.GetPhase(application.DistributionDay, Now);
        var cancellable = application.Status == ApplicationStatus.Pending && phase == DistributionPhase.Accepting
            || application.Status == ApplicationStatus.Approved && phase is DistributionPhase.Allocated or DistributionPhase.Pickup;
        if (!cancellable) return ServiceResult.Fail("Bu başvuru artık geri çekilemez.");

        // An approved meal given back is not handed to the next person automatically; staff serve the waitlist at the counter.
        application.Status = ApplicationStatus.Withdrawn;
        application.StatusChangedAt = Now;

        var pass = await db.PriorityPasses.FirstOrDefaultAsync(p => p.UsedOnApplicationId == applicationId);
        if (pass is not null && phase == DistributionPhase.Accepting) pass.UsedOnApplicationId = null;

        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult.Ok();
    }

    /// <summary>Live position of a pending application, computed with the same ordering the allocation will use.</summary>
    public async Task<QueueInfo?> GetQueueInfoAsync(int applicationId)
    {
        var application = await db.MealApplications.Include(a => a.DistributionDay)
            .FirstOrDefaultAsync(a => a.Id == applicationId);
        if (application is null) return null;

        if (application.Status != ApplicationStatus.Pending)
            return application.QueuePosition is int final
                ? new QueueInfo(final, application.DistributionDay.Capacity, 0)
                : null;

        var pending = await db.MealApplications
            .Where(a => a.DistributionDayId == application.DistributionDayId && a.Status == ApplicationStatus.Pending)
            .Select(a => new { a.Id, a.HasPriority, a.PriorityRank, a.CreatedAt })
            .ToListAsync();

        var ordered = Queue.Order(pending, a => a.HasPriority, a => a.PriorityRank, a => a.CreatedAt, a => a.Id).ToList();
        var position = ordered.FindIndex(a => a.Id == applicationId) + 1;
        return new QueueInfo(position, application.DistributionDay.Capacity, ordered.Count);
    }

    public async Task<bool> HasActivePriorityAsync(string applicantId, int institutionId) =>
        await db.PriorityPasses.AnyAsync(p => p.ApplicantId == applicantId && p.InstitutionId == institutionId
            && p.UsedOnApplicationId == null && p.ExpiredAt == null);
}
