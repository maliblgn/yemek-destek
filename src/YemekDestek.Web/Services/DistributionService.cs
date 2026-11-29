using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;

namespace YemekDestek.Web.Services;

public record DayInput(
    DateOnly Date,
    int? Capacity,
    TimeOnly ApplicationOpens,
    TimeOnly ApplicationCloses,
    TimeOnly PickupStarts,
    TimeOnly PickupEnds,
    string? MenuNote);

/// <summary>Distribution days: creation, editing, cancellation, and the time-driven allocation and completion steps.</summary>
public class DistributionService(
    AppDbContext db,
    TimeProvider clock,
    NotificationService notifications,
    AuditService audit,
    ILogger<DistributionService> logger)
{
    public const int MaxCapacity = 5000;

    public static DistributionPhase GetPhase(DistributionDay day, DateTime nowUtc) => day.Status switch
    {
        DistributionStatus.Cancelled => DistributionPhase.Cancelled,
        DistributionStatus.Completed => DistributionPhase.Completed,
        DistributionStatus.Allocated => nowUtc < day.PickupStartsAt ? DistributionPhase.Allocated : DistributionPhase.Pickup,
        _ => nowUtc < day.ApplicationOpensAt ? DistributionPhase.Upcoming
            : nowUtc < day.ApplicationClosesAt ? DistributionPhase.Accepting
            : day.Capacity == 0 ? DistributionPhase.AwaitingCapacity : DistributionPhase.AwaitingAllocation
    };

    public DistributionPhase GetPhase(DistributionDay day) => GetPhase(day, Now);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<ServiceResult<int>> CreateAsync(int institutionId, DayInput input, string? actorId)
    {
        var error = Validate(input, isNew: true);
        if (error is not null) return ServiceResult<int>.Fail(error);

        var institution = await db.Institutions.FindAsync(institutionId);
        if (institution is null || !institution.IsActive)
            return ServiceResult<int>.Fail("Kurum bulunamadı veya pasif durumda.");

        if (await db.DistributionDays.AnyAsync(d => d.InstitutionId == institutionId && d.Date == input.Date))
            return ServiceResult<int>.Fail("Bu tarih için zaten bir dağıtım kaydı var. Mevcut kaydı düzenleyebilirsiniz.");

        var day = new DistributionDay
        {
            InstitutionId = institutionId,
            CreatedAt = Now,
            CreatedById = actorId
        };
        Apply(day, input);
        db.DistributionDays.Add(day);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            return ServiceResult<int>.Fail("Bu tarih için zaten bir dağıtım kaydı var.");
        }

        await audit.LogAsync(AuditActions.DayCreated, nameof(DistributionDay), day.Id, $"capacity={day.Capacity}");
        return ServiceResult<int>.Ok(day.Id);
    }

    public async Task<ServiceResult> UpdateAsync(int dayId, int institutionId, DayInput input)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var locked = await db.DistributionDays.Where(d => d.Id == dayId && d.InstitutionId == institutionId)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Capacity, d => d.Capacity));
        if (locked == 0) return ServiceResult.Fail("Dağıtım kaydı bulunamadı.");
        var day = await db.DistributionDays.FirstOrDefaultAsync(d => d.Id == dayId && d.InstitutionId == institutionId);
        if (day is null) return ServiceResult.Fail("Dağıtım kaydı bulunamadı.");
        await db.Entry(day).ReloadAsync();
        if (day.Status != DistributionStatus.Scheduled)
            return ServiceResult.Fail("Sıralaması yapılmış, tamamlanmış veya iptal edilmiş bir dağıtım düzenlenemez.");

        var hasApplications = await db.MealApplications.AnyAsync(a => a.DistributionDayId == dayId);
        if (hasApplications && input.Date != day.Date)
            return ServiceResult.Fail("Başvuru alınmış bir dağıtımın tarihi değiştirilemez.");

        if (input.Date != day.Date && await db.DistributionDays.AnyAsync(d => d.InstitutionId == institutionId && d.Date == input.Date && d.Id != dayId))
            return ServiceResult.Fail("Bu tarih için zaten bir dağıtım kaydı var.");

        var error = Validate(input, isNew: false);
        if (error is not null) return ServiceResult.Fail(error);

        Apply(day, input);
        audit.Add(AuditActions.DayUpdated, nameof(DistributionDay), day.Id, $"capacity={day.Capacity}");
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> SetCapacityAsync(int dayId, int institutionId, int capacity)
    {
        if (capacity < 1 || capacity > MaxCapacity) return ServiceResult.Fail($"Porsiyon 1 ile {MaxCapacity} arasında olmalıdır.");
        await using (var tx = await db.Database.BeginTransactionAsync())
        {
            var changed = await db.DistributionDays.Where(d => d.Id == dayId && d.InstitutionId == institutionId
                && d.Status == DistributionStatus.Scheduled && d.PickupEndsAt > Now)
                .ExecuteUpdateAsync(s => s.SetProperty(d => d.Capacity, capacity));
            if (changed == 0) return ServiceResult.Fail("Dağıtım bulunamadı, süresi doldu veya sıralaması zaten yapıldı.");
            await RefreshTrackedDayAsync(dayId, default);
            audit.Add(AuditActions.DayUpdated, nameof(DistributionDay), dayId, $"capacity={capacity}");
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        await AllocateAsync(dayId);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> CloseEarlyAsync(int dayId, int institutionId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.DistributionDays.Where(d => d.Id == dayId && d.InstitutionId == institutionId)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Capacity, d => d.Capacity));
        var day = await db.DistributionDays.FirstOrDefaultAsync(d => d.Id == dayId && d.InstitutionId == institutionId);
        if (day is null) return ServiceResult.Fail("Dağıtım kaydı bulunamadı.");
        await db.Entry(day).ReloadAsync();
        if (day.Capacity == 0) return ServiceResult.Fail("Başvuruları kapatmadan önce porsiyon sayısını girin.");
        if (GetPhase(day) != DistributionPhase.Accepting)
            return ServiceResult.Fail("Yalnızca başvuruya açık bir dağıtım erken kapatılabilir.");

        day.ApplicationClosesAt = Now;
        audit.Add(AuditActions.DayClosedEarly, nameof(DistributionDay), day.Id);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        await tx.DisposeAsync();

        await AllocateAsync(dayId);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> CancelAsync(int dayId, int institutionId, string reason)
    {
        if (string.IsNullOrWhiteSpace(reason)) return ServiceResult.Fail("İptal nedeni yazılmalıdır.");

        await using var tx = await db.Database.BeginTransactionAsync();
        // Serialize cancellation with delivery, allocation and application changes.
        await db.DistributionDays.Where(d => d.Id == dayId && d.InstitutionId == institutionId)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Capacity, d => d.Capacity));
        var day = await db.DistributionDays.Include(d => d.Institution)
            .FirstOrDefaultAsync(d => d.Id == dayId && d.InstitutionId == institutionId);
        if (day is null) return ServiceResult.Fail("Dağıtım kaydı bulunamadı.");
        await db.Entry(day).ReloadAsync();
        if (day.Status is DistributionStatus.Completed or DistributionStatus.Cancelled)
            return ServiceResult.Fail("Tamamlanmış veya zaten iptal edilmiş bir dağıtım iptal edilemez.");
        if (await db.MealApplications.AnyAsync(a => a.DistributionDayId == dayId && a.Status == ApplicationStatus.Delivered))
            return ServiceResult.Fail("Teslimat başlamış bir dağıtım iptal edilemez.");

        var now = Now;
        day.Status = DistributionStatus.Cancelled;
        day.CancelledAt = now;
        day.CancelReason = reason.Trim();

        var affected = await db.MealApplications
            .Where(a => a.DistributionDayId == dayId && (a.Status == ApplicationStatus.Pending || a.Status == ApplicationStatus.Approved || a.Status == ApplicationStatus.Waitlisted))
            .ToListAsync();
        foreach (var a in affected)
        {
            a.Status = ApplicationStatus.Cancelled;
            a.StatusChangedAt = now;
        }

        // Undo every priority effect this day had: passes spent on it, passes it created, passes it let lapse.
        var applicationIds = await db.MealApplications.Where(a => a.DistributionDayId == dayId).Select(a => a.Id).ToListAsync();
        var spent = await db.PriorityPasses.Where(p => p.UsedOnApplicationId != null && applicationIds.Contains(p.UsedOnApplicationId.Value)).ToListAsync();
        spent.ForEach(p => p.UsedOnApplicationId = null);
        var created = await db.PriorityPasses.Where(p => p.SourceDistributionDayId == dayId && p.UsedOnApplicationId == null).ToListAsync();
        db.PriorityPasses.RemoveRange(created);
        var lapsed = await db.PriorityPasses.Where(p => p.ExpiredByDistributionDayId == dayId).ToListAsync();
        lapsed.ForEach(p => { p.ExpiredAt = null; p.ExpiredByDistributionDayId = null; });

        audit.Add(AuditActions.DayCancelled, nameof(DistributionDay), day.Id);
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        await notifications.SendAsync(affected.Select(a => new NotificationMessage(
            a.ApplicantId,
            "Dağıtım iptal edildi",
            $"{day.Institution.Name} - {TurkeyTime.FormatDate(day.Date)} dağıtımı iptal edildi. Neden: {day.CancelReason}",
            "/panel")).ToList());
        return ServiceResult.Ok();
    }

    /// <summary>
    /// Ranks pending applications once the window has closed. Safe to call repeatedly or concurrently:
    /// the status flip from Scheduled to Allocated is a conditional update, so only one caller proceeds.
    /// </summary>
    public async Task<bool> AllocateAsync(int dayId, CancellationToken ct = default)
    {
        var now = Now;
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var claimed = await db.DistributionDays
            .Where(d => d.Id == dayId && d.Status == DistributionStatus.Scheduled && d.Capacity > 0 && d.ApplicationClosesAt <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, DistributionStatus.Allocated).SetProperty(d => d.AllocatedAt, now), ct);
        if (claimed == 0) return false;
        await RefreshTrackedDayAsync(dayId, ct);

        var day = await db.DistributionDays.Include(d => d.Institution).AsNoTracking().FirstAsync(d => d.Id == dayId, ct);
        var pending = await db.MealApplications
            .Where(a => a.DistributionDayId == dayId && a.Status == ApplicationStatus.Pending)
            .ToListAsync(ct);

        var usedCodes = new HashSet<string>();
        var waitlisted = new List<MealApplication>();
        var position = 0;
        foreach (var application in Queue.Order(pending))
        {
            position++;
            application.QueuePosition = position;
            application.StatusChangedAt = now;
            if (position <= day.Capacity)
            {
                application.Status = ApplicationStatus.Approved;
                string code;
                do code = SecureCodes.NewPickupCode(); while (!usedCodes.Add(code));
                application.PickupCode = code;
                application.QrToken = SecureCodes.NewQrToken();
            }
            else
            {
                application.Status = ApplicationStatus.Waitlisted;
                waitlisted.Add(application);
            }
        }

        // Earlier passes for this institution that were not spent on this day have had their "next day".
        var lapsing = await db.PriorityPasses
            .Where(p => p.InstitutionId == day.InstitutionId && p.UsedOnApplicationId == null && p.ExpiredAt == null && p.SourceDate < day.Date)
            .ToListAsync(ct);
        foreach (var pass in lapsing)
        {
            pass.ExpiredAt = now;
            pass.ExpiredByDistributionDayId = dayId;
        }

        for (var i = 0; i < waitlisted.Count; i++)
        {
            db.PriorityPasses.Add(new PriorityPass
            {
                ApplicantId = waitlisted[i].ApplicantId,
                InstitutionId = day.InstitutionId,
                SourceApplicationId = waitlisted[i].Id,
                SourceDistributionDayId = dayId,
                SourceDate = day.Date,
                OriginalPosition = i + 1,
                CreatedAt = now
            });
        }

        audit.Add(AuditActions.DayAllocated, nameof(DistributionDay), dayId,
            $"applications={pending.Count};approved={Math.Min(pending.Count, day.Capacity)};waitlisted={waitlisted.Count}");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        logger.LogInformation("Distribution day {DayId} allocated: {Count} applications, capacity {Capacity}.", dayId, pending.Count, day.Capacity);

        var pickup = $"{TurkeyTime.FormatTime(day.PickupStartsAt)}-{TurkeyTime.FormatTime(day.PickupEndsAt)}";
        var messages = pending.Select(a => a.Status == ApplicationStatus.Approved
            ? new NotificationMessage(a.ApplicantId, "Başvurunuz onaylandı",
                $"{day.Institution.Name} için yemeğiniz ayrıldı. Teslim saati {pickup}, teslim kodunuz {a.PickupCode}.", "/panel")
            : new NotificationMessage(a.ApplicantId, "Bekleme listesindesiniz",
                $"{day.Institution.Name} kontenjanı doldu, bekleme listesinde {a.QueuePosition - day.Capacity}. sıradasınız. " +
                "Bir sonraki dağıtımda başvurursanız öncelikli sıraya alınırsınız.", "/panel")).ToList();
        await notifications.SendAsync(messages, ct);
        return true;
    }

    /// <summary>Closes a day after its pickup window: approved meals nobody collected become no-shows.</summary>
    public async Task<bool> CompleteAsync(int dayId, CancellationToken ct = default)
    {
        var now = Now;
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var claimed = await db.DistributionDays
            .Where(d => d.Id == dayId && d.Status == DistributionStatus.Allocated && d.PickupEndsAt <= now)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.Status, DistributionStatus.Completed).SetProperty(d => d.CompletedAt, now), ct);
        if (claimed == 0) return false;
        await RefreshTrackedDayAsync(dayId, ct);

        var missed = await db.MealApplications
            .Where(a => a.DistributionDayId == dayId && a.Status == ApplicationStatus.Approved)
            .ToListAsync(ct);
        foreach (var a in missed)
        {
            a.Status = ApplicationStatus.NoShow;
            a.StatusChangedAt = now;
        }

        audit.Add(AuditActions.DayCompleted, nameof(DistributionDay), dayId, $"noShow={missed.Count}");
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        await notifications.SendAsync(missed.Select(a => new NotificationMessage(a.ApplicantId, "Yemek teslim alınmadı",
            "Onaylanan yemeğinizi teslim saatinde almadınız. Gelemeyeceğiniz günlerde başvurunuzu geri çekerseniz yemek başka birine ulaşır.",
            "/panel")).ToList(), ct);
        return true;
    }

    /// <summary>Runs every allocation and completion that is due. Called by the background scheduler.</summary>
    public async Task ProcessDueAsync(CancellationToken ct = default)
    {
        var now = Now;
        var toAllocate = await db.DistributionDays
            .Where(d => d.Status == DistributionStatus.Scheduled && d.Capacity > 0 && d.ApplicationClosesAt <= now)
            .Select(d => d.Id).ToListAsync(ct);
        foreach (var id in toAllocate) await ProcessOneAsync(id, () => AllocateAsync(id, ct), ct);

        var toComplete = await db.DistributionDays
            .Where(d => d.Status == DistributionStatus.Allocated && d.PickupEndsAt <= now)
            .Select(d => d.Id).ToListAsync(ct);
        foreach (var id in toComplete) await ProcessOneAsync(id, () => CompleteAsync(id, ct), ct);

        var expired = await db.DistributionDays.Where(d => d.Status == DistributionStatus.Scheduled && d.Capacity == 0 && d.PickupEndsAt <= now)
            .Select(d => new { d.Id, d.InstitutionId }).ToListAsync(ct);
        foreach (var day in expired)
            await ProcessOneAsync(day.Id, () => CancelAsync(day.Id, day.InstitutionId, "Teslim süresi bitene kadar porsiyon bilgisi girilmedi."), ct);
    }

    private async Task ProcessOneAsync(int dayId, Func<Task> action, CancellationToken ct)
    {
        try { await action(); }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            // A rolled-back day's tracked changes must not leak into the next day's save.
            db.ChangeTracker.Clear();
            logger.LogError(ex, "Distribution {DayId} processing failed; other days will continue and this day will be retried.", dayId);
        }
    }

    /// <summary>ExecuteUpdate bypasses the change tracker; an instance already loaded in this scope would keep the old status.</summary>
    private async Task RefreshTrackedDayAsync(int dayId, CancellationToken ct)
    {
        var entry = db.ChangeTracker.Entries<DistributionDay>().FirstOrDefault(e => e.Entity.Id == dayId);
        if (entry is not null) await entry.ReloadAsync(ct);
    }

    private string? Validate(DayInput input, bool isNew)
    {
        var today = TurkeyTime.Today(clock);
        if (isNew && input.Date < today) return "Geçmiş bir tarih için dağıtım açılamaz.";
        if (input.Date > today.AddDays(60)) return "Dağıtım en fazla 60 gün sonrası için planlanabilir.";
        if (input.Capacity.HasValue && (input.Capacity < 1 || input.Capacity > MaxCapacity)) return $"Kontenjan 1 ile {MaxCapacity} arasında olmalıdır; belli değilse boş bırakın.";
        if (input.ApplicationOpens >= input.ApplicationCloses) return "Başvuru bitiş saati başlangıç saatinden sonra olmalıdır.";
        if (input.ApplicationCloses > input.PickupStarts) return "Teslim başlangıcı, başvuru bitişinden önce olamaz.";
        if (input.PickupStarts >= input.PickupEnds) return "Teslim bitiş saati başlangıç saatinden sonra olmalıdır.";
        if (TurkeyTime.ToUtc(input.Date, input.ApplicationCloses) <= Now) return "Başvuru bitiş saati geçmiş olamaz.";
        if (input.MenuNote?.Length > 300) return "Menü notu en fazla 300 karakter olabilir.";
        return null;
    }

    private static void Apply(DistributionDay day, DayInput input)
    {
        day.Date = input.Date;
        day.Capacity = input.Capacity ?? 0;
        day.ApplicationOpensAt = TurkeyTime.ToUtc(input.Date, input.ApplicationOpens);
        day.ApplicationClosesAt = TurkeyTime.ToUtc(input.Date, input.ApplicationCloses);
        day.PickupStartsAt = TurkeyTime.ToUtc(input.Date, input.PickupStarts);
        day.PickupEndsAt = TurkeyTime.ToUtc(input.Date, input.PickupEnds);
        day.MenuNote = string.IsNullOrWhiteSpace(input.MenuNote) ? null : input.MenuNote.Trim();
    }
}
