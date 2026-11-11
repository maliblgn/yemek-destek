using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.ViewModels;

namespace YemekDestek.Web.Services;

/// <summary>Builds the report page for both admins (any institution) and staff (their own only).</summary>
public class ReportPageBuilder(AppDbContext db, ReportService reports, DashboardService dashboard, TimeProvider clock)
{
    public const int MaxRangeDays = 366;

    public ReportFilterViewModel Normalize(DateOnly? from, DateOnly? to, int? institutionId)
    {
        var today = TurkeyTime.Today(clock);
        var end = to ?? today;
        var start = from ?? end.AddDays(-29);
        if (start > end) (start, end) = (end, start);
        if (end.DayNumber - start.DayNumber > MaxRangeDays) start = end.AddDays(-MaxRangeDays);
        return new ReportFilterViewModel { From = start, To = end, InstitutionId = institutionId };
    }

    public async Task<ReportViewModel> BuildAsync(ReportFilterViewModel filter, bool includeInstitutionPicker) => new()
    {
        Filter = filter,
        Summary = await reports.GetSummaryAsync(filter.InstitutionId, filter.From, filter.To),
        Series = await dashboard.GetDailySeriesAsync(filter.From, filter.To, filter.InstitutionId),
        Institutions = includeInstitutionPicker
            ? await db.Institutions.OrderBy(i => i.Name)
                .Select(i => new SelectListItem(i.Name, i.Id.ToString(), i.Id == filter.InstitutionId)).ToListAsync()
            : null
    };
}
