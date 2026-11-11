using Microsoft.AspNetCore.Mvc;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Areas.Staff.Controllers;

public class AnnouncementsController(AnnouncementService announcements) : StaffControllerBase
{
    public async Task<IActionResult> Index() => View("AnnouncementList", await announcements.ListAsync(InstitutionId));

    [HttpGet]
    public IActionResult Create() => View("AnnouncementForm", new AnnouncementFormViewModel());

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var model = await announcements.GetFormAsync(id, InstitutionId);
        return model is null ? NotFound() : View("AnnouncementForm", model);
    }

    [HttpPost]
    public async Task<IActionResult> Save(AnnouncementFormViewModel model)
    {
        if (ModelState.IsValid)
        {
            var result = await announcements.SaveAsync(model, InstitutionId, User.GetUserId());
            if (result.Succeeded)
            {
                TempData["Success"] = "Duyuru yayında.";
                return RedirectToAction(nameof(Index));
            }
            ModelState.AddModelError(string.Empty, result.Error!);
        }
        return View("AnnouncementForm", model);
    }

    [HttpPost]
    public async Task<IActionResult> Delete(int id)
    {
        var result = await announcements.DeleteAsync(id, InstitutionId);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded ? "Duyuru kaldırıldı." : result.Error;
        return RedirectToAction(nameof(Index));
    }
}
