using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
public class AnnouncementsController(AnnouncementService announcements, AppDbContext db) : Controller
{
    public async Task<IActionResult> Index() => View("AnnouncementList", await announcements.ListAsync(null));

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        await LoadInstitutionsAsync();
        return View("AnnouncementForm", new AnnouncementFormViewModel());
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var model = await announcements.GetFormAsync(id, null);
        if (model is null) return NotFound();
        await LoadInstitutionsAsync();
        return View("AnnouncementForm", model);
    }

    [HttpPost]
    public async Task<IActionResult> Save(AnnouncementFormViewModel model)
    {
        if (ModelState.IsValid)
        {
            var result = await announcements.SaveAsync(model, null, User.GetUserId());
            if (result.Succeeded)
            {
                TempData["Success"] = "Duyuru yayında.";
                return RedirectToAction(nameof(Index));
            }
            ModelState.AddModelError(string.Empty, result.Error!);
        }
        await LoadInstitutionsAsync();
        return View("AnnouncementForm", model);
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        var result = await announcements.DeleteAsync(id, null);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded ? "Duyuru kaldırıldı." : result.Error;
        return RedirectToAction(nameof(Index));
    }

    private async Task LoadInstitutionsAsync() =>
        ViewBag.Institutions = await db.Institutions.Where(i => i.IsActive).OrderBy(i => i.Name)
            .Select(i => new SelectListItem(i.Name, i.Id.ToString())).ToListAsync();
}
