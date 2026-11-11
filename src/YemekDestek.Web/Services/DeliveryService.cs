using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;

namespace YemekDestek.Web.Services;

public record DeliveryCandidate(
    int ApplicationId,
    string FullName,
    string MaskedPhone,
    ApplicationStatus Status,
    int? QueuePosition,
    DateTime? DeliveredAt,
    bool CanDeliver,
    string? Warning);

/// <summary>Counter-side lookup and hand-over. Every query is scoped to the staff member's institution.</summary>
public class DeliveryService(AppDbContext db, TimeProvider clock, AuditService audit)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<ServiceResult<DeliveryCandidate>> FindByCodeAsync(int institutionId, string? code)
    {
        code = code?.Trim();
        if (code is null || code.Length != 6 || !code.All(char.IsAsciiDigit))
            return ServiceResult<DeliveryCandidate>.Fail("Teslim kodu 6 haneli olmalıdır.");

        var today = TurkeyTime.Today(clock);
        var id = await db.MealApplications
            .Where(a => a.PickupCode == code && a.DistributionDay.InstitutionId == institutionId && a.DistributionDay.Date == today)
            .Select(a => (int?)a.Id)
            .FirstOrDefaultAsync();
        return id is null
            ? ServiceResult<DeliveryCandidate>.Fail("Bu kod bugünkü dağıtımda bulunamadı.")
            : await GetCandidateAsync(institutionId, id.Value);
    }

    public async Task<ServiceResult<DeliveryCandidate>> FindByQrAsync(int institutionId, string? payload)
    {
        var token = SecureCodes.ParseQrPayload(payload);
        if (token is null) return ServiceResult<DeliveryCandidate>.Fail("QR kod okunamadı veya bu sisteme ait değil.");

        var match = await db.MealApplications
            .Where(a => a.QrToken == token)
            .Select(a => new { a.Id, a.DistributionDay.InstitutionId })
            .FirstOrDefaultAsync();
        if (match is null) return ServiceResult<DeliveryCandidate>.Fail("QR kod geçersiz.");
        if (match.InstitutionId != institutionId) return ServiceResult<DeliveryCandidate>.Fail("Bu QR kod başka bir kuruma ait.");
        return await GetCandidateAsync(institutionId, match.Id);
    }

    public async Task<ServiceResult<DeliveryCandidate>> GetCandidateAsync(int institutionId, int applicationId)
    {
        var a = await db.MealApplications
            .Include(x => x.Applicant)
            .Include(x => x.DistributionDay)
            .FirstOrDefaultAsync(x => x.Id == applicationId && x.DistributionDay.InstitutionId == institutionId);
        if (a is null) return ServiceResult<DeliveryCandidate>.Fail("Başvuru bulunamadı.");

        var check = await CheckDeliverableAsync(a);
        return ServiceResult<DeliveryCandidate>.Ok(new DeliveryCandidate(
            a.Id, a.Applicant.FullName, PhoneNumber.Mask(a.Applicant.PhoneNumber), a.Status, a.QueuePosition, a.DeliveredAt,
            check.Error is null, check.Error ?? check.Warning));
    }

    public async Task<ServiceResult> DeliverAsync(int institutionId, int applicationId, string staffId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var a = await db.MealApplications
            .Include(x => x.DistributionDay)
            .FirstOrDefaultAsync(x => x.Id == applicationId && x.DistributionDay.InstitutionId == institutionId);
        if (a is null) return ServiceResult.Fail("Başvuru bulunamadı.");

        var check = await CheckDeliverableAsync(a);
        if (check.Error is not null) return ServiceResult.Fail(check.Error);

        var now = Now;
        a.Status = ApplicationStatus.Delivered;
        a.StatusChangedAt = now;
        a.DeliveredAt = now;
        a.DeliveredById = staffId;
        audit.Add(AuditActions.Delivered, nameof(MealApplication), a.Id);

        try
        {
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (DbUpdateException)
        {
            return ServiceResult.Fail("Bu kişinin bugün başka bir aktif başvurusu var; teslim yapılamadı.");
        }
        return ServiceResult.Ok();
    }

    private async Task<(string? Error, string? Warning)> CheckDeliverableAsync(MealApplication a)
    {
        var day = a.DistributionDay;
        if (day.Status == DistributionStatus.Cancelled) return ("Bu dağıtım iptal edilmiş.", null);
        if (day.Status == DistributionStatus.Completed) return ("Bu dağıtımın teslim süresi sona ermiş.", null);
        if (day.Status != DistributionStatus.Allocated) return ("Sıralama henüz yapılmadı; teslim başlamadı.", null);

        switch (a.Status)
        {
            case ApplicationStatus.Delivered:
                return ($"Bu başvuru için {TurkeyTime.FormatTime(a.DeliveredAt!.Value)} saatinde teslim yapılmış.", null);
            case ApplicationStatus.Withdrawn:
                return ("Başvuru sahibi başvurusunu geri çekmiş.", null);
            case ApplicationStatus.Approved:
                return (null, Now < day.PickupStartsAt ? $"Teslim saati henüz başlamadı ({TurkeyTime.FormatTime(day.PickupStartsAt)})." : null);
            case ApplicationStatus.Waitlisted:
                var delivered = await db.MealApplications.CountAsync(x => x.DistributionDayId == day.Id && x.Status == ApplicationStatus.Delivered);
                if (delivered >= day.Capacity) return ("Kontenjan kadar teslim yapıldı, yemek kalmadı.", null);

                var elsewhere = await db.MealApplications.AnyAsync(x => x.ApplicantId == a.ApplicantId && x.DistributionDate == a.DistributionDate
                    && x.Id != a.Id && (x.Status == ApplicationStatus.Pending || x.Status == ApplicationStatus.Approved || x.Status == ApplicationStatus.Delivered));
                if (elsewhere) return ("Bu kişinin bugün başka bir kurumda aktif başvurusu var.", null);

                var waitingApproved = await db.MealApplications.CountAsync(x => x.DistributionDayId == day.Id && x.Status == ApplicationStatus.Approved);
                return (null, waitingApproved > 0
                    ? $"Bekleme listesinden teslim. Henüz gelmeyen {waitingApproved} onaylı kişi var; kalan porsiyonu kontrol edin."
                    : "Bekleme listesinden teslim.");
            default:
                return ("Bu başvuru teslim için uygun değil.", null);
        }
    }
}
