namespace YemekDestek.Web.Domain;

public enum InstitutionType
{
    Dormitory = 1,
    Cafeteria = 2,
    Restaurant = 3,
    Hospital = 4,
    Other = 99
}

public enum DistributionStatus
{
    Scheduled = 1,
    Allocated = 2,
    Completed = 3,
    Cancelled = 4
}

/// <summary>Time-derived phase of a distribution day, computed from its stored status and windows.</summary>
public enum DistributionPhase
{
    Upcoming,
    Accepting,
    AwaitingAllocation,
    Allocated,
    Pickup,
    Completed,
    Cancelled,
    AwaitingCapacity
}

public enum ApplicationStatus
{
    Pending = 1,
    Approved = 2,
    Waitlisted = 3,
    Delivered = 4,
    NoShow = 5,
    Withdrawn = 6,
    Cancelled = 7
}
