using YemekDestek.Web.Domain;

namespace YemekDestek.Web.ViewModels;

public record DailyPoint(DateOnly Date, int Applications, int Delivered, int Capacity);

public record InstitutionStatusRow(
    int InstitutionId,
    string Name,
    DistributionDay? Today,
    DistributionPhase? Phase,
    int Applications,
    int Approved,
    int Delivered,
    int Waitlisted,
    int StaffCount);

public class AdminDashboardViewModel
{
    public DateOnly Today { get; init; }
    public int DaysToday { get; init; }
    public int AcceptingToday { get; init; }
    public int AllocatedToday { get; init; }
    public int CompletedToday { get; init; }
    public int CapacityToday { get; init; }
    public int ApplicationsToday { get; init; }
    public int DeliveredToday { get; init; }
    public int WaitlistedToday { get; init; }
    public int ApplicantCount { get; init; }
    public int ActiveApplicants30Days { get; init; }
    public int NewFeedbackCount { get; init; }
    public int TotalDelivered { get; init; }
    public IReadOnlyList<InstitutionStatusRow> Institutions { get; init; } = [];
    public IReadOnlyList<DailyPoint> Last14Days { get; init; } = [];
}
