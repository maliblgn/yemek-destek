using Microsoft.AspNetCore.Mvc;
using YemekDestek.Web.Services;

namespace YemekDestek.Web.Areas.Staff.Controllers;

public class ReportsController(ReportPageBuilder builder, AuditService audit) : StaffControllerBase
{
    public async Task<IActionResult> Index(DateOnly? from, DateOnly? to) =>
        View("Report", await builder.BuildAsync(builder.Normalize(from, to, InstitutionId), includeInstitutionPicker: false));

    public async Task<IActionResult> Export(DateOnly? from, DateOnly? to)
    {
        var filter = builder.Normalize(from, to, InstitutionId);
        var page = await builder.BuildAsync(filter, includeInstitutionPicker: false);
        await audit.LogAsync(AuditActions.ReportExported, details: $"from={filter.From:yyyy-MM-dd};to={filter.To:yyyy-MM-dd};institution={InstitutionId}");
        return File(ReportService.ToCsv(page.Summary), "text/csv; charset=utf-8", $"dagitim-raporu-{filter.From:yyyyMMdd}-{filter.To:yyyyMMdd}.csv");
    }
}
