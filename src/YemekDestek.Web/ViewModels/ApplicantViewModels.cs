using YemekDestek.Web.Domain;
using YemekDestek.Web.Services;

namespace YemekDestek.Web.ViewModels;

public record OpenDayItem(DistributionDay Day, DistributionPhase Phase, int Applications, bool HasPriority, string Tone);

public record AnnouncementItem(string Title, string Body, DateTime PublishedAt, string? InstitutionName);

public class ActiveApplicationViewModel
{
    public required MealApplication Application { get; init; }
    public required DistributionPhase Phase { get; init; }
    public QueueInfo? Queue { get; init; }
    public string? QrSvg { get; init; }
    public bool CanWithdraw { get; init; }
}

public class ApplicantDashboardViewModel
{
    public string FirstName { get; init; } = string.Empty;
    public DateOnly Today { get; init; }
    public ActiveApplicationViewModel? Active { get; init; }
    public IReadOnlyList<OpenDayItem> OpenDays { get; init; } = [];
    public IReadOnlyList<AnnouncementItem> Announcements { get; init; } = [];
    public IReadOnlyList<MealApplication> History { get; init; } = [];
    public IReadOnlyList<string> PriorityInstitutions { get; init; } = [];
    public int TotalDelivered { get; init; }
    public int TotalApplications { get; init; }
    /// <summary>Dates on which the person already holds an application, so other offers that day are disabled.</summary>
    public IReadOnlySet<DateOnly> ActiveDates { get; init; } = new HashSet<DateOnly>();
    public bool IsSuspended { get; init; }
}

public class NotificationsViewModel
{
    public IReadOnlyList<Notification> Items { get; init; } = [];
    public int UnreadCount { get; init; }
    public DateTime NowUtc { get; init; }
    public DateOnly Today { get; init; }
}
