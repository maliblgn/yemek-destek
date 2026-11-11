using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;

namespace YemekDestek.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
public class DashboardController(DashboardService dashboard) : Controller
{
    public async Task<IActionResult> Index() => View(await dashboard.GetAdminDashboardAsync());
}
