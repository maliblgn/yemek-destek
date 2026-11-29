using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Areas.Staff.Controllers;

public class DeliveryController(AppDbContext db, DeliveryService delivery, TimeProvider clock) : StaffControllerBase
{
    public async Task<IActionResult> Index() => View(await BuildAsync());

    [HttpPost]
    [EnableRateLimiting(RateLimits.Lookup)]
    public async Task<IActionResult> Lookup(string? code, string? qr)
    {
        var result = !string.IsNullOrWhiteSpace(qr)
            ? await delivery.FindByQrAsync(InstitutionId, qr)
            : await delivery.FindByCodeAsync(InstitutionId, code);
        return View("Index", await BuildAsync(result.Value, result.Error));
    }

    [HttpGet]
    public async Task<IActionResult> Check(int id)
    {
        var result = await delivery.GetCandidateAsync(InstitutionId, id);
        return View("Index", await BuildAsync(result.Value, result.Error));
    }

    [HttpPost]
    public async Task<IActionResult> Deliver(int id)
    {
        var candidate = await delivery.GetCandidateAsync(InstitutionId, id);
        var result = await delivery.DeliverAsync(InstitutionId, id, User.GetUserId());
        if (!result.Succeeded) return View("Index", await BuildAsync(candidate.Value, result.Error));

        TempData["Success"] = $"{candidate.Value!.FullName} için teslim kaydedildi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> SkipWaitlisted(int id, string? reason)
    {
        var result = await delivery.SkipWaitlistedAsync(InstitutionId, id, reason);
        TempData[result.Succeeded ? "Success" : "Error"] = result.Succeeded
            ? "Kişi bugünkü bekleme sırasından çıkarıldı. İşlem gerekçesi kaydedildi."
            : result.Error;
        return RedirectToAction(nameof(Index));
    }

    private async Task<DeliveryViewModel> BuildAsync(DeliveryCandidate? candidate = null, string? error = null)
    {
        var today = TurkeyTime.Today(clock);
        var day = await db.DistributionDays.FirstOrDefaultAsync(d => d.InstitutionId == InstitutionId && d.Date == today);
        var counts = day is null
            ? new { Delivered = 0, Approved = 0 }
            : new
            {
                Delivered = await db.MealApplications.CountAsync(a => a.DistributionDayId == day.Id && a.Status == ApplicationStatus.Delivered),
                Approved = await db.MealApplications.CountAsync(a => a.DistributionDayId == day.Id
                    && (a.Status == ApplicationStatus.Approved || a.Status == ApplicationStatus.Delivered))
            };

        return new DeliveryViewModel
        {
            Today = day,
            Phase = day is null ? null : DistributionService.GetPhase(day, clock.GetUtcNow().UtcDateTime),
            Delivered = counts.Delivered,
            Approved = counts.Approved,
            Candidate = candidate,
            Error = error
        };
    }
}
