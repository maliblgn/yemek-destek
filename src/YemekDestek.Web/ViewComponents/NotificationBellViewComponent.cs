using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Infrastructure;

namespace YemekDestek.Web.ViewComponents;

public class NotificationBellViewComponent(AppDbContext db) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        var userId = UserClaimsPrincipal.GetUserId();
        var unread = await db.Notifications.CountAsync(n => n.UserId == userId && !n.IsRead);
        return View(unread);
    }
}
