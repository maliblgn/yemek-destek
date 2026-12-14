using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;

namespace YemekDestek.Web.Infrastructure;

/// <summary>Puts the values layouts and staff scoping need into the auth cookie so they are not re-queried per request.</summary>
public class AppClaimsPrincipalFactory(
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole> roleManager,
    IOptions<IdentityOptions> options,
    AppDbContext db)
    : UserClaimsPrincipalFactory<ApplicationUser, IdentityRole>(userManager, roleManager, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(ApplicationUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        identity.AddClaim(new Claim(AppClaims.FullName, user.FullName));

        if (user.InstitutionId is int institutionId)
        {
            var name = await db.Institutions.Where(i => i.Id == institutionId).Select(i => i.Name).FirstOrDefaultAsync();
            identity.AddClaim(new Claim(AppClaims.InstitutionId, institutionId.ToString()));
            identity.AddClaim(new Claim(AppClaims.InstitutionName, name ?? string.Empty));
        }

        if (user.MustChangePassword)
            identity.AddClaim(new Claim(AppClaims.MustChangePassword, "true"));

        return identity;
    }
}

public static class ClaimsPrincipalExtensions
{
    public static string GetUserId(this ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new InvalidOperationException("User is not signed in.");

    public static string GetFullName(this ClaimsPrincipal user) => user.FindFirstValue(AppClaims.FullName) ?? string.Empty;

    public static int? GetInstitutionId(this ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(AppClaims.InstitutionId), out var id) ? id : null;

    public static string GetInstitutionName(this ClaimsPrincipal user) => user.FindFirstValue(AppClaims.InstitutionName) ?? string.Empty;

    public static string RoleLabel(this ClaimsPrincipal user) =>
        user.IsInRole(Roles.Admin) ? "Sistem Yöneticisi"
        : user.IsInRole(Roles.Staff) ? user.GetInstitutionName() is { Length: > 0 } n ? $"Görevli · {n}" : "Görevli"
        : "Başvuru Sahibi";

    /// <summary>Where a signed-in user's "home" is; anonymous visitors get the public landing page.</summary>
    public static string HomeUrl(this ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated != true ? "/"
        : user.IsInRole(Roles.Admin) ? "/yonetim"
        : user.IsInRole(Roles.Staff) ? "/gorevli"
        : "/panel";

    public static string HomeLabel(this ClaimsPrincipal user) =>
        user.IsInRole(Roles.Admin) ? "Yönetim Paneli"
        : user.IsInRole(Roles.Staff) ? "Görevli Paneli"
        : "Panelim";
}

/// <summary>Sends users with a temporary password to the change-password page before anything else.</summary>
public class MustChangePasswordFilter : IAsyncActionFilter
{
    public Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var user = context.HttpContext.User;
        if (user.Identity?.IsAuthenticated == true && user.HasClaim(AppClaims.MustChangePassword, "true"))
        {
            var controller = context.RouteData.Values["controller"]?.ToString();
            var area = context.RouteData.Values["area"]?.ToString();
            if (!(string.IsNullOrEmpty(area) && controller is "Account" or "Legal"))
            {
                context.Result = new RedirectToActionResult("ChangePassword", "Account", new { area = "" });
                return Task.CompletedTask;
            }
        }
        return next();
    }
}

public class TurkishIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError DuplicateUserName(string userName) =>
        new() { Code = nameof(DuplicateUserName), Description = "Bu telefon numarasıyla kayıtlı bir hesap zaten var." };
    public override IdentityError InvalidUserName(string? userName) =>
        new() { Code = nameof(InvalidUserName), Description = "Telefon numarası geçersiz." };
    public override IdentityError PasswordTooShort(int length) =>
        new() { Code = nameof(PasswordTooShort), Description = $"Şifre en az {length} karakter olmalıdır." };
    public override IdentityError PasswordRequiresDigit() =>
        new() { Code = nameof(PasswordRequiresDigit), Description = "Şifre en az bir rakam içermelidir." };
    public override IdentityError PasswordRequiresLower() =>
        new() { Code = nameof(PasswordRequiresLower), Description = "Şifre en az bir küçük harf içermelidir." };
    public override IdentityError PasswordRequiresUpper() =>
        new() { Code = nameof(PasswordRequiresUpper), Description = "Şifre en az bir büyük harf içermelidir." };
    public override IdentityError PasswordRequiresNonAlphanumeric() =>
        new() { Code = nameof(PasswordRequiresNonAlphanumeric), Description = "Şifre en az bir sembol içermelidir." };
    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) =>
        new() { Code = nameof(PasswordRequiresUniqueChars), Description = $"Şifre en az {uniqueChars} farklı karakter içermelidir." };
    public override IdentityError PasswordMismatch() =>
        new() { Code = nameof(PasswordMismatch), Description = "Mevcut şifre hatalı." };
    public override IdentityError ConcurrencyFailure() =>
        new() { Code = nameof(ConcurrencyFailure), Description = "Kayıt başka bir işlem tarafından değiştirildi, lütfen tekrar deneyin." };
    public override IdentityError DefaultError() =>
        new() { Code = nameof(DefaultError), Description = "Beklenmeyen bir hata oluştu." };
}
