using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;

namespace YemekDestek.Web.Services;

/// <summary>
/// KVKK: personal data is erased by anonymising the account, which keeps distribution statistics intact
/// while removing everything that identifies the person.
/// </summary>
public class DataRetentionService(AppDbContext db, UserManager<ApplicationUser> users, TimeProvider clock, AuditService audit, ILogger<DataRetentionService> logger)
{
    public async Task<ServiceResult> AnonymizeAsync(string userId)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null || user.AnonymizedAt is not null) return ServiceResult.Fail("Kullanıcı bulunamadı.");

        var now = clock.GetUtcNow().UtcDateTime;

        // Open applications are withdrawn so no meal is held for a person who no longer exists.
        var open = await db.MealApplications
            .Where(a => a.ApplicantId == userId && (a.Status == ApplicationStatus.Pending || a.Status == ApplicationStatus.Approved))
            .ToListAsync();
        foreach (var a in open)
        {
            a.Status = ApplicationStatus.Withdrawn;
            a.StatusChangedAt = now;
        }
        await db.MealApplications.Where(a => a.ApplicantId == userId).ForEachAsync(a => { a.PickupCode = null; a.QrToken = null; });
        db.PriorityPasses.RemoveRange(db.PriorityPasses.Where(p => p.ApplicantId == userId));
        db.Notifications.RemoveRange(db.Notifications.Where(n => n.UserId == userId));
        await db.SaveChangesAsync();

        var placeholder = "silindi-" + user.Id[..8];
        user.FullName = "Silinmiş Kullanıcı";
        user.PhoneNumber = null;
        user.PhoneNumberConfirmed = false;
        user.Email = null;
        user.NormalizedEmail = null;
        user.UserName = placeholder;
        user.NormalizedUserName = placeholder.ToUpperInvariant();
        user.PasswordHash = null;
        user.AnonymizedAt = now;
        user.IsSuspended = true;
        user.LockoutEnabled = true;
        user.LockoutEnd = DateTimeOffset.MaxValue;
        var result = await users.UpdateAsync(user);
        if (!result.Succeeded) return ServiceResult.Fail("Hesap silinemedi.");
        await users.UpdateSecurityStampAsync(user);

        await audit.LogAsync(AuditActions.AccountDeleted, nameof(ApplicationUser), user.Id);
        return ServiceResult.Ok();
    }

    /// <summary>Anonymises applicants with no activity within the configured retention period.</summary>
    public async Task<int> RunRetentionAsync(CancellationToken ct = default)
    {
        var months = await db.SystemSettings.Select(s => s.DataRetentionMonths).FirstOrDefaultAsync(ct);
        if (months <= 0) return 0;
        var cutoff = clock.GetUtcNow().UtcDateTime.AddMonths(-months);

        var applicantRoleId = await db.Roles.Where(r => r.Name == Roles.Applicant).Select(r => r.Id).FirstOrDefaultAsync(ct);
        var stale = await db.Users
            .Where(u => u.AnonymizedAt == null
                && db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == applicantRoleId)
                && (u.LastLoginAt ?? u.CreatedAt) < cutoff
                && !db.MealApplications.Any(a => a.ApplicantId == u.Id && a.CreatedAt >= cutoff))
            .Select(u => u.Id)
            .ToListAsync(ct);

        foreach (var id in stale) await AnonymizeAsync(id);
        if (stale.Count > 0)
        {
            logger.LogInformation("Retention anonymised {Count} inactive accounts.", stale.Count);
            await audit.LogAsync(AuditActions.RetentionRun, details: $"count={stale.Count};months={months}");
        }
        return stale.Count;
    }
}
