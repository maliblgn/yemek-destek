using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Areas.Staff.Controllers;

public class DashboardController(AppDbContext db, DashboardService dashboard, TimeProvider clock) : StaffControllerBase
{
    public async Task<IActionResult> Index()
    {
        var today = TurkeyTime.Today(clock);
        var now = clock.GetUtcNow().UtcDateTime;
        var status = (await dashboard.GetInstitutionStatusAsync(today, InstitutionId)).FirstOrDefault();

        var upcoming = await db.DistributionDays
            .Where(d => d.InstitutionId == InstitutionId && d.Date > today && d.Status != DistributionStatus.Cancelled)
            .OrderBy(d => d.Date).Take(5)
            .ToListAsync();

        return View(new StaffDashboardViewModel
        {
            InstitutionName = User.GetInstitutionName(),
            Today = today,
            TodayStatus = status,
            Upcoming = upcoming.Select(d => new DayListItem(d.Id, d.Date, d.Capacity, DistributionService.GetPhase(d, now), 0, 0, 0)).ToList(),
            Last14Days = await dashboard.GetDailySeriesAsync(today.AddDays(-13), today, InstitutionId)
        });
    }
}
