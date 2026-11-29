using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;

namespace YemekDestek.Web.Services;

public record DayReportRow(
    int DayId,
    DateOnly Date,
    string Institution,
    DistributionStatus Status,
    int Capacity,
    int Applications,
    int Approved,
    int Delivered,
    int NoShow,
    int Waitlisted,
    int Withdrawn);

public record ReportSummary(
    IReadOnlyList<DayReportRow> Rows,
    int Days,
    int Capacity,
    int Applications,
    int Delivered,
    int NoShow,
    int Waitlisted,
    int UniqueApplicants)
{
    /// <summary>Share of capacity that actually reached someone instead of being thrown away.</summary>
    public double DeliveryRate => Capacity == 0 ? 0 : (double)Delivered / Capacity;
}

public class ReportService(AppDbContext db)
{
    public async Task<ReportSummary> GetSummaryAsync(int? institutionId, DateOnly from, DateOnly to)
    {
        var days = db.DistributionDays.Where(d => d.Date >= from && d.Date <= to && d.Status != DistributionStatus.Cancelled);
        if (institutionId is int id) days = days.Where(d => d.InstitutionId == id);

        var rows = await days
            .OrderByDescending(d => d.Date).ThenBy(d => d.Institution.Name)
            .Select(d => new DayReportRow(
                d.Id,
                d.Date,
                d.Institution.Name,
                d.Status,
                d.Capacity,
                d.Applications.Count(a => a.Status != ApplicationStatus.Withdrawn && a.Status != ApplicationStatus.Cancelled),
                d.Applications.Count(a => a.Status == ApplicationStatus.Approved || a.Status == ApplicationStatus.Delivered || a.Status == ApplicationStatus.NoShow),
                d.Applications.Count(a => a.Status == ApplicationStatus.Delivered),
                d.Applications.Count(a => a.Status == ApplicationStatus.NoShow),
                d.Applications.Count(a => a.Status == ApplicationStatus.Waitlisted),
                d.Applications.Count(a => a.Status == ApplicationStatus.Withdrawn)))
            .ToListAsync();

        var applications = db.MealApplications.Where(a => a.DistributionDate >= from && a.DistributionDate <= to
            && a.DistributionDay.Status != DistributionStatus.Cancelled
            && a.Status != ApplicationStatus.Withdrawn && a.Status != ApplicationStatus.Cancelled);
        if (institutionId is int iid) applications = applications.Where(a => a.DistributionDay.InstitutionId == iid);
        var unique = await applications.Select(a => a.ApplicantId).Distinct().CountAsync();

        return new ReportSummary(
            rows,
            rows.Count,
            rows.Sum(r => r.Capacity),
            rows.Sum(r => r.Applications),
            rows.Sum(r => r.Delivered),
            rows.Sum(r => r.NoShow),
            rows.Sum(r => r.Waitlisted),
            unique);
    }

    /// <summary>Aggregated figures only; contains no personal data, so it can be shared with institutions.</summary>
    public static byte[] ToCsv(ReportSummary summary)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Tarih;Kurum;Durum;Kontenjan;Başvuru;Onaylanan;Teslim Edilen;Gelmeyen;Bekleme Listesi;Geri Çekilen");
        foreach (var r in summary.Rows)
        {
            sb.AppendLine(string.Join(';',
                r.Date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
                Csv(r.Institution),
                Display.Status(r.Status),
                Display.Capacity(r.Capacity), r.Applications, r.Approved, r.Delivered, r.NoShow, r.Waitlisted, r.Withdrawn));
        }
        // BOM so Excel opens Turkish characters correctly.
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(sb.ToString())];
    }

    public static string Csv(string value)
    {
        // Neutralises spreadsheet formula injection as well as separators and quotes.
        if (value.Length > 0 && "=+-@\t\r".Contains(value[0])) value = "'" + value;
        return value.Contains(';') || value.Contains('"') || value.Contains('\n')
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;
    }
}
