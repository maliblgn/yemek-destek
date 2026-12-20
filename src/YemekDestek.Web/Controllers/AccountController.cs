using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Controllers;

[Authorize]
public class AccountController(
    UserManager<ApplicationUser> users,
    SignInManager<ApplicationUser> signIn,
    AuditService audit,
    DataRetentionService retention,
    TimeProvider clock) : Controller
{
    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToHome();
        return View(new LoginViewModel { ReturnUrl = returnUrl });
    }

    [AllowAnonymous]
    [HttpPost]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        const string invalid = "Telefon numarası veya şifre hatalı.";
        var phone = PhoneNumber.Normalize(model.Phone);
        var user = phone is null ? null : await users.FindByNameAsync(phone);
        if (user is null || user.AnonymizedAt is not null)
        {
            ModelState.AddModelError(string.Empty, invalid);
            return View(model);
        }

        if (user.IsSuspended)
        {
            ModelState.AddModelError(string.Empty, await users.CheckPasswordAsync(user, model.Password)
                ? "Hesabınız askıya alınmış. Lütfen kurum görevlisiyle görüşün."
                : invalid);
            return View(model);
        }

        var result = await signIn.PasswordSignInAsync(user, model.Password, model.RememberMe, lockoutOnFailure: true);
        if (result.IsLockedOut)
        {
            ModelState.AddModelError(string.Empty, "Çok fazla hatalı deneme yapıldı. Hesabınız 15 dakika süreyle kilitlendi.");
            await audit.LogAsync(AuditActions.LoginFailed, nameof(ApplicationUser), user.Id, "locked_out");
            return View(model);
        }
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, invalid);
            await audit.LogAsync(AuditActions.LoginFailed, nameof(ApplicationUser), user.Id);
            return View(model);
        }

        user.LastLoginAt = clock.GetUtcNow().UtcDateTime;
        await users.UpdateAsync(user);
        await audit.LogAsync(AuditActions.Login, nameof(ApplicationUser), user.Id);

        if (user.MustChangePassword) return RedirectToAction(nameof(ChangePassword));
        if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl)) return LocalRedirect(model.ReturnUrl);
        return await RedirectToHomeAsync(user);
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Register()
    {
        if (User.Identity?.IsAuthenticated == true) return RedirectToHome();
        return View(new RegisterViewModel());
    }

    [AllowAnonymous]
    [HttpPost]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        var phone = PhoneNumber.Normalize(model.Phone);
        if (phone is null) ModelState.AddModelError(nameof(model.Phone), Validation.PhoneMessage);
        if (!ModelState.IsValid) return View(model);

        var now = clock.GetUtcNow().UtcDateTime;
        var user = new ApplicationUser
        {
            UserName = phone,
            PhoneNumber = phone,
            FullName = model.FullName.Trim(),
            CreatedAt = now,
            KvkkConsentAt = now,
            KvkkConsentVersion = KvkkInfo.CurrentVersion
        };

        var result = await users.CreateAsync(user, model.Password);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors)
                ModelState.AddModelError(e.Code == nameof(IdentityErrorDescriber.DuplicateUserName) ? nameof(model.Phone) : string.Empty, e.Description);
            return View(model);
        }

        await users.AddToRoleAsync(user, Roles.Applicant);
        await audit.LogAsync(AuditActions.Register, nameof(ApplicationUser), user.Id);
        await signIn.SignInAsync(user, isPersistent: true);
        TempData["Success"] = "Hesabınız oluşturuldu. Açık dağıtımlara aşağıdan başvurabilirsiniz.";
        return Redirect("/panel");
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return Redirect("/");
    }

    [HttpGet]
    public async Task<IActionResult> Profile()
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        return View(new ProfileViewModel
        {
            FullName = user.FullName,
            Phone = PhoneNumber.Format(user.PhoneNumber),
            Role = User.RoleLabel(),
            CreatedAt = user.CreatedAt,
            KvkkConsentAt = user.KvkkConsentAt,
            KvkkConsentVersion = user.KvkkConsentVersion,
            CanDeleteSelf = User.IsInRole(Roles.Applicant)
        });
    }

    [HttpGet]
    public IActionResult ChangePassword() => View(new ChangePasswordViewModel());

    [HttpPost]
    public async Task<IActionResult> ChangePassword(ChangePasswordViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();

        if (model.NewPassword == model.CurrentPassword)
        {
            ModelState.AddModelError(nameof(model.NewPassword), "Yeni şifre mevcut şifreden farklı olmalıdır.");
            return View(model);
        }

        var result = await users.ChangePasswordAsync(user, model.CurrentPassword, model.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors)
                ModelState.AddModelError(e.Code == nameof(IdentityErrorDescriber.PasswordMismatch) ? nameof(model.CurrentPassword) : nameof(model.NewPassword), e.Description);
            return View(model);
        }

        if (user.MustChangePassword)
        {
            user.MustChangePassword = false;
            await users.UpdateAsync(user);
        }
        await audit.LogAsync(AuditActions.PasswordChanged, nameof(ApplicationUser), user.Id);
        await signIn.RefreshSignInAsync(user);
        TempData["Success"] = "Şifreniz güncellendi.";
        return await RedirectToHomeAsync(user);
    }

    [HttpPost]
    [Authorize(Roles = Roles.Applicant)]
    public async Task<IActionResult> DeleteAccount(DeleteAccountViewModel model)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();

        if (!ModelState.IsValid || !await users.CheckPasswordAsync(user, model.Password))
        {
            TempData["Error"] = "Şifre hatalı; hesabınız silinmedi.";
            return RedirectToAction(nameof(Profile));
        }

        var result = await retention.AnonymizeAsync(user.Id);
        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Profile));
        }

        await signIn.SignOutAsync();
        TempData["Success"] = "Hesabınız ve kişisel verileriniz silindi.";
        return Redirect("/");
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult ForgotPassword() => View();

    [AllowAnonymous]
    [HttpGet]
    public IActionResult AccessDenied() => View();

    private IActionResult RedirectToHome() => Redirect(User.HomeUrl());

    private async Task<IActionResult> RedirectToHomeAsync(ApplicationUser user)
    {
        if (await users.IsInRoleAsync(user, Roles.Admin)) return Redirect("/yonetim");
        if (await users.IsInRoleAsync(user, Roles.Staff)) return Redirect("/gorevli");
        return Redirect("/panel");
    }
}
