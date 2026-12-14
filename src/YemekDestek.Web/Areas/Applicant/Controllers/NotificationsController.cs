using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Areas.Applicant.Controllers;

[Area("Applicant")]
[Authorize(Roles = Roles.Applicant)]
public class NotificationsController(AppDbContext db, TimeProvider clock) : Controller
{
    public async Task<IActionResult> Index()
    {
        var userId = User.GetUserId();
        var items = await db.Notifications
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .Take(50)
            .ToListAsync();

        // Shown once with their unread marker, then marked read for the next visit.
        await db.Notifications.Where(n => n.UserId == userId && !n.IsRead).ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));
        return View(new NotificationsViewModel
        {
            Items = items,
            UnreadCount = items.Count(n => !n.IsRead),
            NowUtc = clock.GetUtcNow().UtcDateTime,
            Today = TurkeyTime.Today(clock)
        });
    }
}
