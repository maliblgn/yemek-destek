using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Services;

public class InstitutionRequestService(AppDbContext db, TimeProvider clock, AuditService audit)
{
    public async Task<ServiceResult> SubmitAsync(InstitutionRequestViewModel model)
    {
        var validation = new List<System.ComponentModel.DataAnnotations.ValidationResult>();
        if (!System.ComponentModel.DataAnnotations.Validator.TryValidateObject(model, new(model), validation, true))
            return ServiceResult.Fail("Lütfen başvuru bilgilerini kontrol edin.");
        var name = model.Name.Trim();
        var phone = PhoneNumber.Normalize(model.ContactPhone);
        if (phone is null) return ServiceResult.Fail(Validation.PhoneMessage);
        var normalized = name.ToUpperInvariant();
        if (await db.Institutions.AnyAsync(i => i.Name.ToUpper() == normalized)
            || await db.InstitutionRequests.AnyAsync(r => r.NormalizedName == normalized && r.Status == InstitutionRequestStatus.Pending))
            return ServiceResult.Fail("Bu kurum için kayıt veya değerlendirmede olan bir başvuru var. Lütfen yönetimle iletişime geçin.");
        db.InstitutionRequests.Add(new InstitutionRequest
        {
            Name = name,
            NormalizedName = normalized,
            Type = model.Type,
            Address = model.Address.Trim(),
            City = model.City.Trim(),
            District = model.District.Trim(),
            ContactName = model.ContactName.Trim(),
            ContactPhone = phone,
            ContactEmail = model.ContactEmail?.Trim(),
            Note = model.Note?.Trim(),
            CreatedAt = clock.GetUtcNow().UtcDateTime,
            ConsentVersion = KvkkInfo.CurrentVersion
        });
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); return ServiceResult.Fail("Başvuru kaydedilemedi; aynı kuruma ait bir başvuru zaten bulunuyor olabilir."); }
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> ReviewAsync(int id, bool approve, string? note, string reviewerId)
    {
        note = note?.Trim();
        if (note?.Length > 500 || (!approve && string.IsNullOrWhiteSpace(note)))
            return ServiceResult.Fail("Ret için gerekçe girin; değerlendirme notu en fazla 500 karakter olabilir.");
        await using var tx = await db.Database.BeginTransactionAsync();
        var now = clock.GetUtcNow().UtcDateTime;
        // Conditional write claims a pending request once, across concurrent reviewers.
        var changed = await db.InstitutionRequests.Where(r => r.Id == id && r.Status == InstitutionRequestStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, approve ? InstitutionRequestStatus.Approved : InstitutionRequestStatus.Rejected)
                .SetProperty(r => r.ReviewedAt, now).SetProperty(r => r.ReviewedById, reviewerId).SetProperty(r => r.ReviewNote, note));
        if (changed == 0) return ServiceResult.Fail("Başvuru bulunamadı veya daha önce değerlendirildi.");
        var request = await db.InstitutionRequests.SingleAsync(r => r.Id == id);
        await db.Entry(request).ReloadAsync();
        if (approve)
        {
            if (await db.Institutions.AnyAsync(i => i.Name.ToUpper() == request.NormalizedName))
                return ServiceResult.Fail("Bu adla bir kurum zaten kayıtlı. Başvuruyu onaylamadan önce mevcut kaydı kontrol edin.");
            request.Institution = new Institution
            {
                Name = request.Name,
                Type = request.Type,
                Address = request.Address,
                City = request.City,
                District = request.District,
                ContactPhone = request.ContactPhone,
                CreatedAt = now
            };
        }
        audit.Add(approve ? "institution_request.approved" : "institution_request.rejected", nameof(InstitutionRequest), id);
        try { await db.SaveChangesAsync(); await tx.CommitAsync(); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); return ServiceResult.Fail("Başvuru işlenemedi; kurum kaydını kontrol edip tekrar deneyin."); }
        return ServiceResult.Ok();
    }
}
