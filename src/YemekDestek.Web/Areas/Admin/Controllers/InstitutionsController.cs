using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
public class InstitutionsController(AppDbContext db, AuditService audit, TimeProvider clock) : Controller
{
    public async Task<IActionResult> Index()
    {
        var staffRoleId = await db.Roles.Where(r => r.Name == Roles.Staff).Select(r => r.Id).FirstOrDefaultAsync();
        var items = await db.Institutions
            .OrderByDescending(i => i.IsActive).ThenBy(i => i.Name)
            .Select(i => new InstitutionListItem(i.Id, i.Name, i.Type, i.District, i.City, i.IsActive,
                i.Staff.Count(u => !u.IsSuspended && db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == staffRoleId)),
                i.DistributionDays.Count(d => d.Status != DistributionStatus.Cancelled)))
            .ToListAsync();
        return View(items);
    }

    [HttpGet]
    public IActionResult Create() => View("Form", new InstitutionFormViewModel());

    [HttpPost]
    public async Task<IActionResult> Create(InstitutionFormViewModel model)
    {
        await ValidateAsync(model);
        if (!ModelState.IsValid) return View("Form", model);

        var institution = new Institution { CreatedAt = clock.GetUtcNow().UtcDateTime };
        Map(model, institution);
        db.Institutions.Add(institution);
        await db.SaveChangesAsync();
        await audit.LogAsync(AuditActions.InstitutionCreated, nameof(Institution), institution.Id);

        TempData["Success"] = $"{institution.Name} eklendi. Şimdi bu kuruma görevli tanımlayabilirsiniz.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet]
    public async Task<IActionResult> Edit(int id)
    {
        var i = await db.Institutions.FindAsync(id);
        if (i is null) return NotFound();
        return View("Form", new InstitutionFormViewModel
        {
            Id = i.Id,
            Name = i.Name,
            Type = i.Type,
            Address = i.Address,
            District = i.District,
            City = i.City,
            ContactPhone = i.ContactPhone,
            IsActive = i.IsActive,
            DefaultCapacity = i.DefaultCapacity,
            DefaultApplicationOpens = i.DefaultApplicationOpens,
            DefaultApplicationCloses = i.DefaultApplicationCloses,
            DefaultPickupStarts = i.DefaultPickupStarts,
            DefaultPickupEnds = i.DefaultPickupEnds
        });
    }

    [HttpPost]
    public async Task<IActionResult> Edit(int id, InstitutionFormViewModel model)
    {
        var institution = await db.Institutions.FindAsync(id);
        if (institution is null) return NotFound();
        model.Id = id;
        await ValidateAsync(model);
        if (!ModelState.IsValid) return View("Form", model);

        Map(model, institution);
        audit.Add(AuditActions.InstitutionUpdated, nameof(Institution), institution.Id, $"active={institution.IsActive}");
        await db.SaveChangesAsync();
        TempData["Success"] = "Kurum bilgileri güncellendi.";
        return RedirectToAction(nameof(Index));
    }

    private async Task ValidateAsync(InstitutionFormViewModel model)
    {
        var name = model.Name?.Trim() ?? string.Empty;
        if (await db.Institutions.AnyAsync(i => i.Name == name && i.Id != model.Id))
            ModelState.AddModelError(nameof(model.Name), "Bu adla kayıtlı bir kurum zaten var.");
        if (model.DefaultApplicationOpens >= model.DefaultApplicationCloses)
            ModelState.AddModelError(nameof(model.DefaultApplicationCloses), "Başvuru bitişi başlangıçtan sonra olmalıdır.");
        if (model.DefaultApplicationCloses > model.DefaultPickupStarts)
            ModelState.AddModelError(nameof(model.DefaultPickupStarts), "Teslim, başvuru bitişinden önce başlayamaz.");
        if (model.DefaultPickupStarts >= model.DefaultPickupEnds)
            ModelState.AddModelError(nameof(model.DefaultPickupEnds), "Teslim bitişi başlangıçtan sonra olmalıdır.");
    }

    private static void Map(InstitutionFormViewModel m, Institution i)
    {
        i.Name = m.Name.Trim();
        i.Type = m.Type;
        i.Address = m.Address.Trim();
        i.District = m.District.Trim();
        i.City = m.City.Trim();
        i.ContactPhone = string.IsNullOrWhiteSpace(m.ContactPhone) ? null : m.ContactPhone.Trim();
        i.IsActive = m.IsActive;
        i.DefaultCapacity = m.DefaultCapacity;
        i.DefaultApplicationOpens = m.DefaultApplicationOpens;
        i.DefaultApplicationCloses = m.DefaultApplicationCloses;
        i.DefaultPickupStarts = m.DefaultPickupStarts;
        i.DefaultPickupEnds = m.DefaultPickupEnds;
    }
}
