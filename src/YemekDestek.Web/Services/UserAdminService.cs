using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;

namespace YemekDestek.Web.Services;

/// <summary>Account operations performed by administrators and staff on behalf of other people.</summary>
public class UserAdminService(UserManager<ApplicationUser> users, AppDbContext db, TimeProvider clock, AuditService audit)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <returns>The temporary password to hand to the new staff member.</returns>
    public async Task<ServiceResult<string>> CreateStaffAsync(string fullName, string phoneInput, int institutionId)
    {
        var phone = PhoneNumber.Normalize(phoneInput);
        if (phone is null) return ServiceResult<string>.Fail("Telefon numarası geçersiz.");
        if (!await db.Institutions.AnyAsync(i => i.Id == institutionId && i.IsActive))
            return ServiceResult<string>.Fail("Seçilen kurum bulunamadı veya pasif.");
        if (await users.FindByNameAsync(phone) is not null)
            return ServiceResult<string>.Fail("Bu telefon numarasıyla kayıtlı bir hesap var. Görevli hesabı için farklı bir numara kullanın.");

        var password = SecureCodes.NewTemporaryPassword();
        var user = new ApplicationUser
        {
            UserName = phone,
            PhoneNumber = phone,
            FullName = fullName.Trim(),
            InstitutionId = institutionId,
            CreatedAt = Now,
            MustChangePassword = true
        };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded) return ServiceResult<string>.Fail(string.Join(" ", result.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, Roles.Staff);
        await audit.LogAsync(AuditActions.StaffCreated, nameof(ApplicationUser), user.Id, $"institution={institutionId}");
        return ServiceResult<string>.Ok(password);
    }

    public async Task<ServiceResult> UpdateStaffAsync(string userId, string fullName, int institutionId)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null || !await users.IsInRoleAsync(user, Roles.Staff)) return ServiceResult.Fail("Görevli bulunamadı.");
        if (!await db.Institutions.AnyAsync(i => i.Id == institutionId)) return ServiceResult.Fail("Seçilen kurum bulunamadı.");

        var institutionChanged = user.InstitutionId != institutionId;
        user.FullName = fullName.Trim();
        user.InstitutionId = institutionId;
        await users.UpdateAsync(user);
        // Staff scoping lives in the cookie, so a move between institutions must invalidate existing sessions.
        if (institutionChanged) await users.UpdateSecurityStampAsync(user);
        await audit.LogAsync(AuditActions.StaffUpdated, nameof(ApplicationUser), user.Id, $"institution={institutionId}");
        return ServiceResult.Ok();
    }

    /// <summary>Counter registration for people without a smartphone. Staff confirm the person was informed and consented.</summary>
    public async Task<ServiceResult<(ApplicationUser User, string Password)>> CreateApplicantAtCounterAsync(string fullName, string phoneInput, string staffId)
    {
        var phone = PhoneNumber.Normalize(phoneInput);
        if (phone is null) return ServiceResult<(ApplicationUser, string)>.Fail("Telefon numarası geçersiz.");
        if (await users.FindByNameAsync(phone) is not null)
            return ServiceResult<(ApplicationUser, string)>.Fail("Bu numarayla kayıtlı bir hesap zaten var; arama ile bulabilirsiniz.");

        var password = SecureCodes.NewTemporaryPassword();
        var now = Now;
        var user = new ApplicationUser
        {
            UserName = phone,
            PhoneNumber = phone,
            FullName = fullName.Trim(),
            CreatedAt = now,
            CreatedByStaffId = staffId,
            KvkkConsentAt = now,
            KvkkConsentVersion = KvkkInfo.CurrentVersion,
            MustChangePassword = true
        };
        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded) return ServiceResult<(ApplicationUser, string)>.Fail(string.Join(" ", result.Errors.Select(e => e.Description)));
        await users.AddToRoleAsync(user, Roles.Applicant);
        await audit.LogAsync(AuditActions.UserCreatedAtCounter, nameof(ApplicationUser), user.Id);
        return ServiceResult<(ApplicationUser, string)>.Ok((user, password));
    }

    /// <param name="allowedRoles">Roles the caller may reset; staff may only reset applicants.</param>
    public async Task<ServiceResult<string>> ResetPasswordAsync(string userId, params string[] allowedRoles)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null || user.AnonymizedAt is not null) return ServiceResult<string>.Fail("Kullanıcı bulunamadı.");
        var roles = await users.GetRolesAsync(user);
        if (roles.Count == 0 || roles.Any(role => !allowedRoles.Contains(role))) return ServiceResult<string>.Fail("Bu kullanıcının şifresini sıfırlama yetkiniz yok.");

        var password = SecureCodes.NewTemporaryPassword();
        await using var tx = await db.Database.BeginTransactionAsync();
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var result = await users.ResetPasswordAsync(user, token, password);
        if (!result.Succeeded) return ServiceResult<string>.Fail("Şifre sıfırlanamadı.");

        user.MustChangePassword = true;
        user.LockoutEnd = user.IsSuspended ? DateTimeOffset.MaxValue : null;
        user.AccessFailedCount = 0;
        var updated = await users.UpdateAsync(user);
        if (!updated.Succeeded) return ServiceResult<string>.Fail("Şifre sıfırlanamadı.");
        await audit.LogAsync(AuditActions.PasswordReset, nameof(ApplicationUser), user.Id);
        await tx.CommitAsync();
        return ServiceResult<string>.Ok(password);
    }

    public async Task<ServiceResult> SetSuspendedAsync(string userId, bool suspended, string actorId)
    {
        if (userId == actorId) return ServiceResult.Fail("Kendi hesabınızı askıya alamazsınız.");
        var user = await users.FindByIdAsync(userId);
        if (user is null || user.AnonymizedAt is not null) return ServiceResult.Fail("Kullanıcı bulunamadı.");
        if (await users.IsInRoleAsync(user, Roles.Admin)) return ServiceResult.Fail("Yönetici hesapları askıya alınamaz.");

        user.IsSuspended = suspended;
        user.LockoutEnabled = true;
        user.LockoutEnd = suspended ? DateTimeOffset.MaxValue : null;
        await users.UpdateAsync(user);
        await users.UpdateSecurityStampAsync(user);
        await audit.LogAsync(suspended ? AuditActions.UserSuspended : AuditActions.UserReactivated, nameof(ApplicationUser), user.Id);
        return ServiceResult.Ok();
    }
}
