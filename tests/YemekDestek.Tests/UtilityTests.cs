using YemekDestek.Web.Domain;
using YemekDestek.Web.Infrastructure;
using YemekDestek.Web.Services;

namespace YemekDestek.Tests;

public class UtilityTests
{
    [Theory]
    [InlineData("5551234567", "+905551234567")]
    [InlineData("05551234567", "+905551234567")]
    [InlineData("+90 555 123 45 67", "+905551234567")]
    [InlineData("90 (555) 123-45-67", "+905551234567")]
    [InlineData("0 (555) 123 45 67", "+905551234567")]
    public void Phone_numbers_are_normalized(string input, string expected) =>
        Assert.Equal(expected, PhoneNumber.Normalize(input));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("3121234567")]     // landline
    [InlineData("555123456")]      // too short
    [InlineData("555123456789")]   // too long
    [InlineData("abc")]
    public void Invalid_phone_numbers_are_rejected(string? input) => Assert.Null(PhoneNumber.Normalize(input));

    [Fact]
    public void Phone_formatting_and_masking()
    {
        Assert.Equal("0 (555) 123 45 67", PhoneNumber.Format("+905551234567"));
        Assert.Equal("0 (555) *** ** 67", PhoneNumber.Mask("+905551234567"));
        Assert.Equal("-", PhoneNumber.Mask(null));
    }

    [Fact]
    public void Turkey_time_conversion_is_utc_plus_three()
    {
        var utc = TurkeyTime.ToUtc(new DateOnly(2026, 11, 11), new TimeOnly(17, 0));
        Assert.Equal(new DateTime(2026, 11, 11, 14, 0, 0, DateTimeKind.Utc), utc);
        Assert.Equal("17:00", TurkeyTime.FormatTime(utc));
    }

    [Fact]
    public void Notification_times_are_relative_within_a_day()
    {
        var now = new DateTime(2026, 11, 11, 12, 0, 0, DateTimeKind.Utc);
        Assert.Equal("Az önce", Display.Relative(now.AddSeconds(-20), now));
        Assert.Equal("5 dakika önce", Display.Relative(now.AddMinutes(-5), now));
        Assert.Equal("3 saat önce", Display.Relative(now.AddHours(-3), now));
        Assert.Equal("15:00", Display.Relative(now.AddDays(-2), now));   // older items sit under a date heading

        var today = new DateOnly(2026, 11, 11);
        Assert.Equal("Bugün", Display.DayHeading(today, today));
        Assert.Equal("Dün", Display.DayHeading(today.AddDays(-1), today));
        Assert.StartsWith("9 Kasım 2026", Display.DayHeading(today.AddDays(-2), today));
    }

    [Fact]
    public void Unknown_notification_titles_fall_back_to_a_neutral_style()
    {
        Assert.Equal(("bi-check2-circle", "green"), Display.NotificationStyle("Başvurunuz onaylandı"));
        Assert.Equal(("bi-bell", "blue"), Display.NotificationStyle("Başka bir başlık"));
    }

    [Fact]
    public void Queue_orders_priority_first_then_by_time()
    {
        var t = new DateTime(2026, 11, 11, 10, 0, 0, DateTimeKind.Utc);
        var apps = new[]
        {
            new MealApplication { Id = 1, CreatedAt = t },
            new MealApplication { Id = 2, CreatedAt = t.AddSeconds(5), HasPriority = true, PriorityRank = 2 },
            new MealApplication { Id = 3, CreatedAt = t.AddSeconds(9), HasPriority = true, PriorityRank = 1 },
            new MealApplication { Id = 4, CreatedAt = t },   // same instant as #1: id breaks the tie
        };
        Assert.Equal([3, 2, 1, 4], Queue.Order(apps).Select(a => a.Id));
    }

    [Fact]
    public void Codes_have_the_expected_shape()
    {
        for (var i = 0; i < 200; i++)
        {
            Assert.Matches("^[0-9]{6}$", SecureCodes.NewPickupCode());
            Assert.Matches("^[0-9A-F]{32}$", SecureCodes.NewQrToken());
            Assert.Matches("^[a-z]{6}[2-9]{4}$", SecureCodes.NewTemporaryPassword());
        }
    }

    [Theory]
    [InlineData("=HYPERLINK(\"x\")", "\"'=HYPERLINK(\"\"x\"\")\"")]
    [InlineData("+1", "'+1")]
    [InlineData("Ali;Veli", "\"Ali;Veli\"")]
    [InlineData("Ayşe Yılmaz", "Ayşe Yılmaz")]
    public void Csv_cells_are_escaped(string input, string expected) => Assert.Equal(expected, ReportService.Csv(input));
}
