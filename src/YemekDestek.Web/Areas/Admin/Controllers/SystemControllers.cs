using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Areas.Admin.Controllers;

public record AuditRow(AuditLog Log, string? ActorName);

[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
public class AuditController(AppDbContext db) : Controller
{
    private const int PageSize = 50;

    public async Task<IActionResult> Index(string? type, int page = 1)
    {
        page = Math.Max(1, page);
        var query = db.AuditLogs.AsQueryable();
        if (!string.IsNullOrWhiteSpace(type)) query = query.Where(a => a.Action.StartsWith(type));

        var total = await query.CountAsync();
        var rows = await query
            .OrderByDescending(a => a.Id)
            .Skip((page - 1) * PageSize).Take(PageSize)
            .Select(a => new AuditRow(a, db.Users.Where(u => u.Id == a.ActorId).Select(u => u.FullName).FirstOrDefault()))
            .ToListAsync();

        ViewBag.Type = type;
        return View(new PagedList<AuditRow>(rows, page, PageSize, total));
    }
}

[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
public class FeedbackController(AppDbContext db) : Controller
{
    private const int PageSize = 30;

    public async Task<IActionResult> Index(int page = 1)
    {
        page = Math.Max(1, page);
        var total = await db.Feedbacks.CountAsync();
        var items = await db.Feedbacks.OrderByDescending(f => f.Id).Skip((page - 1) * PageSize).Take(PageSize).ToListAsync();
        ViewBag.Average = total == 0 ? 0 : await db.Feedbacks.AverageAsync(f => f.Rating);
        return View(new PagedList<Feedback>(items, page, PageSize, total));
    }
}

[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
public class SettingsController(AppDbContext db, AuditService audit, DataRetentionService retention) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var s = await db.SystemSettings.FirstAsync();
        return View(new SettingsViewModel
        {
            DataRetentionMonths = s.DataRetentionMonths,
            NoShowWarningThreshold = s.NoShowWarningThreshold,
            SmsEnabled = s.SmsEnabled
        });
    }

    [HttpPost]
    public async Task<IActionResult> Index(SettingsViewModel model)
    {
        if (!ModelState.IsValid) return View(model);
        var s = await db.SystemSettings.FirstAsync();
        s.DataRetentionMonths = model.DataRetentionMonths;
        s.NoShowWarningThreshold = model.NoShowWarningThreshold;
        s.SmsEnabled = model.SmsEnabled;
        audit.Add(AuditActions.SettingsUpdated, nameof(SystemSettings), s.Id,
            $"retention={s.DataRetentionMonths};noShow={s.NoShowWarningThreshold};sms={s.SmsEnabled}");
        await db.SaveChangesAsync();
        TempData["Success"] = "Ayarlar kaydedildi.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    public async Task<IActionResult> RunRetention()
    {
        var count = await retention.RunRetentionAsync();
        TempData["Success"] = count == 0 ? "Saklama süresini aşan hesap bulunamadı." : $"{count} hareketsiz hesap anonimleştirildi.";
        return RedirectToAction(nameof(Index));
    }
}
