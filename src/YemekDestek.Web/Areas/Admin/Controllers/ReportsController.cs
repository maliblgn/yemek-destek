using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;

namespace YemekDestek.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
public class ReportsController(ReportPageBuilder builder, AuditService audit) : Controller
{
    public async Task<IActionResult> Index(DateOnly? from, DateOnly? to, int? institutionId) =>
        View("Report", await builder.BuildAsync(builder.Normalize(from, to, institutionId), includeInstitutionPicker: true));

    public async Task<IActionResult> Export(DateOnly? from, DateOnly? to, int? institutionId)
    {
        var filter = builder.Normalize(from, to, institutionId);
        var page = await builder.BuildAsync(filter, includeInstitutionPicker: false);
        await audit.LogAsync(AuditActions.ReportExported, details: $"from={filter.From:yyyy-MM-dd};to={filter.To:yyyy-MM-dd};institution={institutionId}");
        return File(ReportService.ToCsv(page.Summary), "text/csv; charset=utf-8", $"dagitim-raporu-{filter.From:yyyyMMdd}-{filter.To:yyyyMMdd}.csv");
    }
}
