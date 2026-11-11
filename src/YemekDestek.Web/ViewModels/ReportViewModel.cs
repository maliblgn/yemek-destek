using Microsoft.AspNetCore.Mvc.Rendering;
using YemekDestek.Web.Services;

namespace YemekDestek.Web.ViewModels;

public class ReportViewModel
{
    public required ReportFilterViewModel Filter { get; init; }
    public required ReportSummary Summary { get; init; }
    public IReadOnlyList<DailyPoint> Series { get; init; } = [];
    /// <summary>Null for staff, whose reports are always their own institution.</summary>
    public IReadOnlyList<SelectListItem>? Institutions { get; init; }
}
