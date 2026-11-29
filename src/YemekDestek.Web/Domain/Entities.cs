using Microsoft.AspNetCore.Identity;

namespace YemekDestek.Web.Domain;

public enum InstitutionRequestStatus { Pending = 1, Approved = 2, Rejected = 3 }

public class InstitutionRequest
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string NormalizedName { get; set; } = string.Empty;
    public InstitutionType Type { get; set; }
    public string Address { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public string ContactName { get; set; } = string.Empty;
    public string ContactPhone { get; set; } = string.Empty;
    public string? ContactEmail { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
    public string ConsentVersion { get; set; } = string.Empty;
    public InstitutionRequestStatus Status { get; set; } = InstitutionRequestStatus.Pending;
    public DateTime? ReviewedAt { get; set; }
    public string? ReviewedById { get; set; }
    public string? ReviewNote { get; set; }
    public int? InstitutionId { get; set; }
    public Institution? Institution { get; set; }
}

public class ApplicationUser : IdentityUser
{
    public string FullName { get; set; } = string.Empty;

    /// <summary>Set only for staff accounts; scopes every staff query.</summary>
    public int? InstitutionId { get; set; }
    public Institution? Institution { get; set; }

    public bool IsSuspended { get; set; }
    public bool MustChangePassword { get; set; }

    public DateTime? KvkkConsentAt { get; set; }
    public string? KvkkConsentVersion { get; set; }

    /// <summary>Staff member who registered this person at the counter, if any.</summary>
    public string? CreatedByStaffId { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? LastLoginAt { get; set; }
    public DateTime? AnonymizedAt { get; set; }
}

public class Institution
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public InstitutionType Type { get; set; }
    public string Address { get; set; } = string.Empty;
    public string District { get; set; } = string.Empty;
    public string City { get; set; } = string.Empty;
    public string? ContactPhone { get; set; }
    public bool IsActive { get; set; } = true;

    public int DefaultCapacity { get; set; } = 30;
    public TimeOnly DefaultApplicationOpens { get; set; } = new(17, 0);
    public TimeOnly DefaultApplicationCloses { get; set; } = new(18, 0);
    public TimeOnly DefaultPickupStarts { get; set; } = new(19, 0);
    public TimeOnly DefaultPickupEnds { get; set; } = new(20, 0);

    public DateTime CreatedAt { get; set; }

    public ICollection<DistributionDay> DistributionDays { get; set; } = new List<DistributionDay>();
    public ICollection<ApplicationUser> Staff { get; set; } = new List<ApplicationUser>();
}

public class DistributionDay
{
    public int Id { get; set; }
    public int InstitutionId { get; set; }
    public Institution Institution { get; set; } = null!;

    /// <summary>Local (Europe/Istanbul) calendar date of the distribution.</summary>
    public DateOnly Date { get; set; }
    // Zero means the institution is collecting preliminary applications; no meals are allocated yet.
    public int Capacity { get; set; }

    // All instants are stored in UTC.
    public DateTime ApplicationOpensAt { get; set; }
    public DateTime ApplicationClosesAt { get; set; }
    public DateTime PickupStartsAt { get; set; }
    public DateTime PickupEndsAt { get; set; }

    public string? MenuNote { get; set; }
    public DistributionStatus Status { get; set; } = DistributionStatus.Scheduled;

    public DateTime? AllocatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public string? CancelReason { get; set; }

    public string? CreatedById { get; set; }
    public DateTime CreatedAt { get; set; }

    public ICollection<MealApplication> Applications { get; set; } = new List<MealApplication>();
}

public class MealApplication
{
    public int Id { get; set; }
    public int DistributionDayId { get; set; }
    public DistributionDay DistributionDay { get; set; } = null!;

    /// <summary>Copy of the day's date so a person can hold only one active application per date across institutions.</summary>
    public DateOnly DistributionDate { get; set; }

    public string ApplicantId { get; set; } = string.Empty;
    public ApplicationUser Applicant { get; set; } = null!;

    public DateTime CreatedAt { get; set; }
    public ApplicationStatus Status { get; set; } = ApplicationStatus.Pending;
    public DateTime StatusChangedAt { get; set; }

    public bool HasPriority { get; set; }
    /// <summary>Position the person held on the previous waitlist; orders priority holders among themselves.</summary>
    public int? PriorityRank { get; set; }

    /// <summary>Final rank assigned at allocation (1-based).</summary>
    public int? QueuePosition { get; set; }

    public string? PickupCode { get; set; }
    public string? QrToken { get; set; }

    public DateTime? DeliveredAt { get; set; }
    public string? DeliveredById { get; set; }

    /// <summary>Staff member who applied on the person's behalf at the counter.</summary>
    public string? CreatedByStaffId { get; set; }
}

public class PriorityPass
{
    public int Id { get; set; }
    public string ApplicantId { get; set; } = string.Empty;
    public ApplicationUser Applicant { get; set; } = null!;
    public int InstitutionId { get; set; }
    public Institution Institution { get; set; } = null!;

    public int SourceApplicationId { get; set; }
    public int SourceDistributionDayId { get; set; }
    public DateOnly SourceDate { get; set; }
    public int OriginalPosition { get; set; }
    public DateTime CreatedAt { get; set; }

    public int? UsedOnApplicationId { get; set; }
    public DateTime? ExpiredAt { get; set; }
    /// <summary>The allocation that let this pass lapse; lets a cancelled day restore it.</summary>
    public int? ExpiredByDistributionDayId { get; set; }

    public bool IsActive => UsedOnApplicationId is null && ExpiredAt is null;
}

public class Announcement
{
    public int Id { get; set; }
    /// <summary>Null means a system-wide announcement.</summary>
    public int? InstitutionId { get; set; }
    public Institution? Institution { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public DateTime PublishedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public string? AuthorId { get; set; }
}

public class Notification
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string? Link { get; set; }
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class AuditLog
{
    public long Id { get; set; }
    public string? ActorId { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public string? Details { get; set; }
    public string? IpAddress { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class Feedback
{
    public int Id { get; set; }
    public string? UserId { get; set; }
    public int Rating { get; set; }
    public string Message { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}

/// <summary>Single-row table holding settings administrators can change at runtime.</summary>
public class SystemSettings
{
    public int Id { get; set; } = 1;
    public int DataRetentionMonths { get; set; } = 24;
    public int NoShowWarningThreshold { get; set; } = 3;
    public bool SmsEnabled { get; set; }
}
