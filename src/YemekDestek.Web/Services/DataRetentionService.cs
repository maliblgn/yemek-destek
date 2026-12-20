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

        await using var tx = await db.Database.BeginTransactionAsync();
        var committed = false;
        try
        {
            var now = clock.GetUtcNow().UtcDateTime;
            // Conditional database updates do not overwrite a delivery with a stale
            // application snapshot. Every mutation, including Identity, shares this transaction.
            await db.MealApplications
                .Where(a => a.ApplicantId == userId && (a.Status == ApplicationStatus.Pending || a.Status == ApplicationStatus.Approved || a.Status == ApplicationStatus.Waitlisted))
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.Status, ApplicationStatus.Withdrawn)
                    .SetProperty(a => a.StatusChangedAt, now));
            await db.MealApplications.Where(a => a.ApplicantId == userId)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.PickupCode, (string?)null).SetProperty(a => a.QrToken, (string?)null));
            await db.PriorityPasses.Where(p => p.ApplicantId == userId).ExecuteDeleteAsync();
            await db.Notifications.Where(n => n.UserId == userId).ExecuteDeleteAsync();

            // Previously loaded entities must not write the old personal data back later.
            db.ChangeTracker.Clear();
            user = await users.FindByIdAsync(userId);
            if (user is null || user.AnonymizedAt is not null) return ServiceResult.Fail("Kullanıcı bulunamadı.");
            var placeholder = "silindi-" + user.Id;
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
            var stamp = await users.UpdateSecurityStampAsync(user);
            if (!stamp.Succeeded) return ServiceResult.Fail("Hesap oturumları kapatılamadı; silme işlemi geri alındı.");

            await audit.LogAsync(AuditActions.AccountDeleted, nameof(ApplicationUser), user.Id);
            await tx.CommitAsync();
            committed = true;
            return ServiceResult.Ok();
        }
        catch (DbUpdateException ex)
        {
            logger.LogError(ex, "Account anonymisation failed; transaction rolled back.");
            return ServiceResult.Fail("Hesap silinemedi. İşlem geri alındı; tekrar deneyin.");
        }
        finally
        {
            if (!committed)
            {
                await tx.RollbackAsync();
                db.ChangeTracker.Clear();
            }
        }
    }

    /// <summary>Anonymises applicants with no activity within the configured retention period.</summary>
    public async Task<int> RunRetentionAsync(CancellationToken ct = default)
    {
        var months = await db.SystemSettings.Select(s => s.DataRetentionMonths).FirstOrDefaultAsync(ct);
        if (months <= 0) return 0;
        var cutoff = clock.GetUtcNow().UtcDateTime.AddMonths(-months);
        var cleared = await db.AuditLogs.Where(a => a.CreatedAt < cutoff && a.IpAddress != null)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.IpAddress, (string?)null), ct);
        if (cleared > 0)
            logger.LogInformation("Retention cleared IP addresses from {Count} audit records.", cleared);

        var applicantRoleId = await db.Roles.Where(r => r.Name == Roles.Applicant).Select(r => r.Id).FirstOrDefaultAsync(ct);
        var stale = await db.Users
            .Where(u => u.AnonymizedAt == null
                && db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == applicantRoleId)
                && (u.LastLoginAt ?? u.CreatedAt) < cutoff
                && !db.MealApplications.Any(a => a.ApplicantId == u.Id && a.CreatedAt >= cutoff))
            .Select(u => u.Id)
            .ToListAsync(ct);

        var count = 0;
        foreach (var id in stale)
        {
            ct.ThrowIfCancellationRequested();
            if ((await AnonymizeAsync(id)).Succeeded) count++;
        }
        if (count > 0)
        {
            logger.LogInformation("Retention anonymised {Count} inactive accounts.", count);
            await audit.LogAsync(AuditActions.RetentionRun, details: $"count={count};months={months}");
        }
        return count;
    }
}
