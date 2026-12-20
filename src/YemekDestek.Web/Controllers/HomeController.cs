using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Controllers;

[AllowAnonymous]
public class HomeController(AppDbContext db, TimeProvider clock) : Controller
{
    public async Task<IActionResult> Index()
    {
        // The landing page is for visitors; once signed in, "home" means the user's own panel.
        if (User.Identity?.IsAuthenticated == true) return Redirect(User.HomeUrl());

        var today = TurkeyTime.Today(clock);
        var now = clock.GetUtcNow().UtcDateTime;

        var institutions = await db.Institutions
            .Where(i => i.IsActive)
            .OrderBy(i => i.Name)
            .Select(i => new
            {
                i.Name,
                i.Type,
                i.District,
                i.City,
                Today = i.DistributionDays.FirstOrDefault(d => d.Date == today && d.Status != DistributionStatus.Cancelled)
            })
            .ToListAsync();

        var dayIds = institutions.Where(i => i.Today != null).Select(i => i.Today!.Id).ToList();
        var counts = await db.MealApplications
            .Where(a => dayIds.Contains(a.DistributionDayId) && a.Status != ApplicationStatus.Withdrawn && a.Status != ApplicationStatus.Cancelled)
            .GroupBy(a => a.DistributionDayId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Key, x => x.Count);

        return View(new HomeViewModel
        {
            Institutions = institutions.Select(i => new InstitutionTodayItem(
                i.Name, i.Type, i.District, i.City, i.Today,
                i.Today is null ? null : Services.DistributionService.GetPhase(i.Today, now),
                i.Today is null ? 0 : counts.GetValueOrDefault(i.Today.Id))).ToList(),
            InstitutionCount = institutions.Count,
            Today = today,
            TotalDelivered = await db.MealApplications.CountAsync(a => a.Status == ApplicationStatus.Delivered)
        });
    }

    [HttpGet]
    [Route("nasil-isler")]
    public IActionResult HowItWorks() => View();

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    [EnableRateLimiting(RateLimits.DistributionUpdates)]
    public async Task<IActionResult> DistributionUpdates()
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var today = TurkeyTime.Today(clock);
        var days = await db.DistributionDays.AsNoTracking().Where(d => d.Date == today && d.Institution.IsActive)
            .Select(d => new { Day = d, Applications = d.Applications.Count(a => a.Status != ApplicationStatus.Withdrawn && a.Status != ApplicationStatus.Cancelled) }).ToListAsync();
        return Json(new
        {
            serverTime = now,
            distributions = days.Select(x => new
            {
                id = x.Day.Id,
                capacity = x.Day.Capacity,
                applications = x.Applications,
                phase = Services.DistributionService.GetPhase(x.Day, now).ToString(),
                phaseLabel = Services.Display.Phase(Services.DistributionService.GetPhase(x.Day, now)),
                badge = Services.Display.Badge(Services.DistributionService.GetPhase(x.Day, now)),
                opensAt = x.Day.ApplicationOpensAt,
                closesAt = x.Day.ApplicationClosesAt,
                pickupStartsAt = x.Day.PickupStartsAt,
                pickupEndsAt = x.Day.PickupEndsAt
            })
        });
    }

    [HttpGet]
    public IActionResult Feedback() => View(new FeedbackViewModel { Rating = 5 });

    [HttpPost]
    [EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> Feedback(FeedbackViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        db.Feedbacks.Add(new Feedback
        {
            UserId = User.Identity?.IsAuthenticated == true ? User.GetUserId() : null,
            Rating = model.Rating,
            Message = model.Message.Trim(),
            CreatedAt = clock.GetUtcNow().UtcDateTime
        });
        await db.SaveChangesAsync();
        TempData["Success"] = "Görüşünüz için teşekkür ederiz. Sistemi geliştirmek için değerlendireceğiz.";
        return RedirectToAction(nameof(Feedback));
    }

    [Route("Home/Status/{code:int}")]
    public IActionResult Status(int code)
    {
        Response.StatusCode = code;
        var (title, message) = code switch
        {
            404 => ("Sayfa bulunamadı", "Aradığınız sayfa taşınmış veya kaldırılmış olabilir."),
            403 => ("Erişim yok", "Bu sayfayı görüntüleme yetkiniz bulunmuyor."),
            429 => ("Çok fazla istek", "Kısa sürede çok fazla deneme yapıldı. Lütfen bir dakika sonra tekrar deneyin."),
            _ => ("Bir sorun oluştu", "İsteğiniz işlenemedi. Lütfen daha sonra tekrar deneyin.")
        };
        return View("Status", new StatusViewModel { Code = code, Title = title, Message = message });
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() =>
        View("Status", new StatusViewModel { Code = 500, Title = "Beklenmeyen bir hata oluştu", Message = "Sorun kayıt altına alındı. Lütfen birkaç dakika sonra tekrar deneyin." });
}
