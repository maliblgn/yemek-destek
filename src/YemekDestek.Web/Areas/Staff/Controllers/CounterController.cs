using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Areas.Staff.Controllers;

/// <summary>
/// Counter work for people without a smartphone. The phone number is posted, never put in the URL;
/// after an action it travels in TempData so the person stays on screen.
/// </summary>
public class CounterController(
    AppDbContext db,
    UserManager<ApplicationUser> users,
    UserAdminService admin,
    ApplicationService applications,
    TimeProvider clock) : StaffControllerBase
{
    private const string PhoneKey = "CounterPhone";

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var phone = TempData[PhoneKey] as string;
        return View(await BuildAsync(phone, searched: phone is not null));
    }

    [HttpPost]
    [EnableRateLimiting(RateLimits.Lookup)]
    public async Task<IActionResult> Search(string? phone)
    {
        var normalized = PhoneNumber.Normalize(phone);
        if (normalized is null)
        {
            TempData["Error"] = Validation.PhoneMessage;
            return RedirectToAction(nameof(Index));
        }
        return View("Index", await BuildAsync(normalized, searched: true));
    }

    [HttpPost]
    public async Task<IActionResult> Register([Bind(Prefix = "Register")] CounterRegisterViewModel model)
    {
        if (!ModelState.IsValid)
        {
            var vm = await BuildAsync(PhoneNumber.Normalize(model.Phone), searched: false);
            return View("Index", new CounterViewModel { Today = vm.Today, Phase = vm.Phase, Register = model });
        }

        var result = await admin.CreateApplicantAtCounterAsync(model.FullName, model.Phone, User.GetUserId());
        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error;
            TempData[PhoneKey] = PhoneNumber.Normalize(model.Phone);
            return RedirectToAction(nameof(Index));
        }

        var (user, password) = result.Value;
        Response.Headers.CacheControl = "no-store";
        TempData[PhoneKey] = user.PhoneNumber;
        return View("TemporaryPassword", new TemporaryPasswordViewModel(user.FullName, PhoneNumber.Format(user.PhoneNumber), password,
            Url.Action(nameof(Index))!, "Gişe ekranına dön ve başvuru yap"));
    }

    [HttpPost]
    public async Task<IActionResult> Apply(string userId)
    {
        var user = await users.FindByIdAsync(userId);
        if (user is null || !await users.IsInRoleAsync(user, Roles.Applicant)) return NotFound();

        var today = TurkeyTime.Today(clock);
        var day = await db.DistributionDays.FirstOrDefaultAsync(d => d.InstitutionId == InstitutionId && d.Date == today && d.Status == DistributionStatus.Scheduled);
        if (day is null)
        {
            TempData["Error"] = "Bugün başvuruya açık bir dağıtımınız yok.";
        }
        else
        {
            var result = await applications.ApplyAsync(user.Id, day.Id, User.GetUserId());
            TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
                ? $"{user.FullName} adına başvuru yapıldı. Sonuç başvuru süresi bitince belli olacak; teslim kodunu kişiye iletin."
                : result.Error;
        }
        TempData[PhoneKey] = user.PhoneNumber;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> ResetPassword(string userId)
    {
        var result = await admin.ResetPasswordAsync(userId, Roles.Applicant);
        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Index));
        }
        var user = await users.FindByIdAsync(userId);
        Response.Headers.CacheControl = "no-store";
        TempData[PhoneKey] = user!.PhoneNumber;
        return View("TemporaryPassword", new TemporaryPasswordViewModel(user.FullName, PhoneNumber.Format(user.PhoneNumber), result.Value!,
            Url.Action(nameof(Index))!, "Gişe ekranına dön"));
    }

    private async Task<CounterViewModel> BuildAsync(string? phone, bool searched)
    {
        var today = TurkeyTime.Today(clock);
        var day = await db.DistributionDays.FirstOrDefaultAsync(d => d.InstitutionId == InstitutionId && d.Date == today && d.Status != DistributionStatus.Cancelled);

        DistributionPhase? phase = day is null ? null : DistributionService.GetPhase(day, clock.GetUtcNow().UtcDateTime);
        CounterPerson? person = null;
        if (phone is not null)
        {
            var user = await db.Users.FirstOrDefaultAsync(u => u.UserName == phone && u.AnonymizedAt == null);
            if (user is not null)
            {
                var roles = await users.GetRolesAsync(user);
                if (roles.Count != 1 || !roles.Contains(Roles.Applicant))
                    return new CounterViewModel { IsPersonnel = true, Today = day, Phase = phase, Searched = searched };

                var todayApplication = await db.MealApplications
                    .Include(a => a.DistributionDay).ThenInclude(d => d.Institution)
                    .Where(a => a.ApplicantId == user.Id && a.DistributionDate == today && a.Status != ApplicationStatus.Withdrawn && a.Status != ApplicationStatus.Cancelled)
                    .OrderByDescending(a => a.CreatedAt)
                    .FirstOrDefaultAsync();
                var noShow = await db.MealApplications.CountAsync(a => a.ApplicantId == user.Id && a.Status == ApplicationStatus.NoShow);
                person = new CounterPerson(user.Id, user.FullName, PhoneNumber.Format(user.PhoneNumber), user.IsSuspended, todayApplication, noShow);
            }
        }

        return new CounterViewModel
        {
            Phone = phone is null ? null : phone[3..],
            Searched = searched,
            Person = person,
            Today = day,
            Phase = phase,
            Register = new CounterRegisterViewModel { Phone = searched && person is null && phone is not null ? phone[3..] : string.Empty }
        };
    }
}
