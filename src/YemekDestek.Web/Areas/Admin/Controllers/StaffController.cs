using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
public class StaffController(AppDbContext db, UserManager<ApplicationUser> users, UserAdminService admin) : Controller
{
    public async Task<IActionResult> Index(int? institutionId)
    {
        var staffRoleId = await db.Roles.Where(r => r.Name == Roles.Staff).Select(r => r.Id).FirstAsync();
        var query = db.Users.Where(u => db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == staffRoleId));
        if (institutionId is int id) query = query.Where(u => u.InstitutionId == id);

        var items = await query
            .OrderBy(u => u.IsSuspended).ThenBy(u => u.Institution!.Name).ThenBy(u => u.FullName)
            .Select(u => new StaffListItem(u.Id, u.FullName, u.PhoneNumber, u.Institution!.Name, u.IsSuspended, u.LastLoginAt))
            .ToListAsync();

        ViewBag.Institutions = await InstitutionOptionsAsync(institutionId, includeInactive: true);
        ViewBag.InstitutionId = institutionId;
        return View(items);
    }

    [HttpGet]
    public async Task<IActionResult> Create(int? institutionId, int? requestId)
    {
        ViewBag.Institutions = await InstitutionOptionsAsync(institutionId);
        var model = new StaffFormViewModel { InstitutionId = institutionId ?? 0 };
        if (requestId.HasValue)
        {
            var request = await db.InstitutionRequests.AsNoTracking().SingleOrDefaultAsync(r => r.Id == requestId
                && r.InstitutionId == institutionId && r.Status == InstitutionRequestStatus.Approved);
            if (request is not null) { model.FullName = request.ContactName; model.Phone = request.ContactPhone[3..]; }
        }
        return View("Form", model);
    }

    [HttpPost]
    public async Task<IActionResult> Create(StaffFormViewModel model)
    {
        if (string.IsNullOrWhiteSpace(model.Phone)) ModelState.AddModelError(nameof(model.Phone), "Telefon numarası zorunludur.");
        if (!ModelState.IsValid)
        {
            ViewBag.Institutions = await InstitutionOptionsAsync(model.InstitutionId);
            return View("Form", model);
        }

        var result = await admin.CreateStaffAsync(model.FullName, model.Phone!, model.InstitutionId);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            ViewBag.Institutions = await InstitutionOptionsAsync(model.InstitutionId);
            return View("Form", model);
        }

        return TemporaryPassword(model.FullName, PhoneNumber.Normalize(model.Phone)!, result.Value!);
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null || !await users.IsInRoleAsync(user, Roles.Staff)) return NotFound();
        ViewBag.Institutions = await InstitutionOptionsAsync(user.InstitutionId, includeInactive: true);
        ViewBag.Phone = PhoneNumber.Format(user.PhoneNumber);
        ViewBag.IsSuspended = user.IsSuspended;
        return View("Form", new StaffFormViewModel { Id = user.Id, FullName = user.FullName, InstitutionId = user.InstitutionId ?? 0 });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(string id, StaffFormViewModel model)
    {
        ModelState.Remove(nameof(model.Phone));
        if (!ModelState.IsValid)
        {
            ViewBag.Institutions = await InstitutionOptionsAsync(model.InstitutionId, includeInactive: true);
            return View("Form", model);
        }

        var result = await admin.UpdateStaffAsync(id, model.FullName, model.InstitutionId);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded ? "Görevli bilgileri güncellendi." : result.Error;
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> ResetPassword(string id)
    {
        var result = await admin.ResetPasswordAsync(id, Roles.Staff);
        if (!result.Succeeded)
        {
            TempData["Error"] = result.Error;
            return RedirectToAction(nameof(Index));
        }
        var user = await users.FindByIdAsync(id);
        return TemporaryPassword(user!.FullName, user.PhoneNumber!, result.Value!);
    }

    [HttpPost]
    public async Task<IActionResult> Suspend(string id, bool suspend)
    {
        var result = await admin.SetSuspendedAsync(id, suspend, User.GetUserId());
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? suspend ? "Görevli hesabı askıya alındı; açık oturumları birkaç dakika içinde kapanır." : "Görevli hesabı yeniden etkinleştirildi."
            : result.Error;
        return RedirectToAction(nameof(Index));
    }

    private IActionResult TemporaryPassword(string fullName, string phone, string password)
    {
        Response.Headers.CacheControl = "no-store";
        return View("TemporaryPassword", new TemporaryPasswordViewModel(fullName, PhoneNumber.Format(phone), password, Url.Action(nameof(Index))!, "Personel listesine dön"));
    }

    private async Task<List<SelectListItem>> InstitutionOptionsAsync(int? selected, bool includeInactive = false) =>
        await db.Institutions
            .Where(i => includeInactive || i.IsActive)
            .OrderBy(i => i.Name)
            .Select(i => new SelectListItem(i.IsActive ? i.Name : i.Name + " (pasif)", i.Id.ToString(), i.Id == selected))
            .ToListAsync();
}
