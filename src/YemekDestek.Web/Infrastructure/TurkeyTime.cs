namespace YemekDestek.Web.Infrastructure;

/// <summary>Conversions between stored UTC instants and Turkey local time, which is what every user sees.</summary>
public static class TurkeyTime
{
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    public static DateTime ToLocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    public static DateTime ToUtc(DateOnly date, TimeOnly time) =>
        TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(time, DateTimeKind.Unspecified), Zone);

    public static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(ToLocal(clock.GetUtcNow().UtcDateTime));

    public static DateTime NowLocal(TimeProvider clock) => ToLocal(clock.GetUtcNow().UtcDateTime);

    public static string FormatTime(DateTime utc) => ToLocal(utc).ToString("HH:mm");

    public static string FormatDateTime(DateTime utc) => ToLocal(utc).ToString("dd.MM.yyyy HH:mm");

    public static string FormatDate(DateOnly date) => date.ToString("d MMMM yyyy, dddd");
}
