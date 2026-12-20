using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Services;

/// <param name="scope">Null for administrators (all announcements); an institution id restricts staff to their own.</param>
public class AnnouncementService(AppDbContext db, TimeProvider clock, AuditService audit)
{
    public async Task<IReadOnlyList<Announcement>> ListAsync(int? scope) =>
        await db.Announcements
            .Include(a => a.Institution)
            .Where(a => scope == null || a.InstitutionId == scope)
            .OrderByDescending(a => a.PublishedAt)
            .Take(200)
            .ToListAsync();

    public async Task<AnnouncementFormViewModel?> GetFormAsync(int id, int? scope)
    {
        var a = await db.Announcements.FirstOrDefaultAsync(x => x.Id == id && (scope == null || x.InstitutionId == scope));
        return a is null ? null : new AnnouncementFormViewModel
        {
            Id = a.Id,
            Title = a.Title,
            Body = a.Body,
            InstitutionId = a.InstitutionId,
            ExpiresOn = a.ExpiresAt is DateTime e ? DateOnly.FromDateTime(TurkeyTime.ToLocal(e)) : null
        };
    }

    public async Task<ServiceResult> SaveAsync(AnnouncementFormViewModel model, int? scope, string authorId)
    {
        var today = TurkeyTime.Today(clock);
        if (model.ExpiresOn is DateOnly exp && exp < today) return ServiceResult.Fail("Yayından kalkış tarihi geçmiş olamaz.");
        if (scope is null && model.InstitutionId is int target && !await db.Institutions.AnyAsync(i => i.Id == target))
            return ServiceResult.Fail("Seçilen kurum bulunamadı.");

        Announcement? entity;
        if (model.Id is int id)
        {
            entity = await db.Announcements.FirstOrDefaultAsync(x => x.Id == id && (scope == null || x.InstitutionId == scope));
            if (entity is null) return ServiceResult.Fail("Duyuru bulunamadı.");
        }
        else
        {
            entity = new Announcement { PublishedAt = clock.GetUtcNow().UtcDateTime, AuthorId = authorId };
            db.Announcements.Add(entity);
        }

        entity.Title = model.Title.Trim();
        entity.Body = model.Body.Trim();
        entity.InstitutionId = scope ?? model.InstitutionId;
        // Expires at the end of the chosen local day.
        entity.ExpiresAt = model.ExpiresOn is DateOnly d ? TurkeyTime.ToUtc(d.AddDays(1), TimeOnly.MinValue) : null;

        await db.SaveChangesAsync();
        await audit.LogAsync(AuditActions.AnnouncementSaved, nameof(Announcement), entity.Id);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> DeleteAsync(int id, int? scope)
    {
        var entity = await db.Announcements.FirstOrDefaultAsync(x => x.Id == id && (scope == null || x.InstitutionId == scope));
        if (entity is null) return ServiceResult.Fail("Duyuru bulunamadı.");
        db.Announcements.Remove(entity);
        audit.Add(AuditActions.AnnouncementDeleted, nameof(Announcement), id);
        await db.SaveChangesAsync();
        return ServiceResult.Ok();
    }
}
