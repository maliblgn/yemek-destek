using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Areas.Admin.Controllers;

[Area("Admin"), Authorize(Roles = Roles.Admin)]
public class InstitutionRequestsController(AppDbContext db, InstitutionRequestService requests) : Controller
{
    public async Task<IActionResult> Index(InstitutionRequestStatus? status, int page = 1)
    {
        page = Math.Max(1, page);
        var query = db.InstitutionRequests.AsNoTracking();
        if (status.HasValue) query = query.Where(r => r.Status == status);
        ViewBag.Status = status;
        return View(new PagedList<InstitutionRequest>(await query.OrderBy(r => r.Status).ThenByDescending(r => r.CreatedAt)
            .Skip((page - 1) * 30).Take(30).ToListAsync(), page, 30, await query.CountAsync()));
    }
    public async Task<IActionResult> Details(int id)
    {
        var item = await db.InstitutionRequests.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id);
        return item is null ? NotFound() : View(item);
    }
    [HttpPost]
    public async Task<IActionResult> Review(int id, bool approve, string? note)
    {
        var result = await requests.ReviewAsync(id, approve, note, User.GetUserId());
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? approve ? "Başvuru onaylandı ve kurum oluşturuldu. Şimdi yetkili hesabı tanımlayabilirsiniz." : "Başvuru reddedildi."
            : result.Error;
        return RedirectToAction(nameof(Details), new { id });
    }
}
