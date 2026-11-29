using System.Security.Claims;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;

namespace YemekDestek.Web.Services;

/// <summary>Records who did what. Details must never contain names or phone numbers.</summary>
public class AuditService(AppDbContext db, IHttpContextAccessor http, TimeProvider clock)
{
    public void Add(string action, string? entityType = null, object? entityId = null, string? details = null)
    {
        var context = http.HttpContext;
        db.AuditLogs.Add(new AuditLog
        {
            ActorId = context?.User.FindFirstValue(ClaimTypes.NameIdentifier),
            Action = action,
            EntityType = entityType,
            EntityId = entityId?.ToString(),
            Details = details,
            IpAddress = context?.Connection.RemoteIpAddress?.ToString(),
            CreatedAt = clock.GetUtcNow().UtcDateTime
        });
    }

    public async Task LogAsync(string action, string? entityType = null, object? entityId = null, string? details = null)
    {
        Add(action, entityType, entityId, details);
        await db.SaveChangesAsync();
    }
}

public static class AuditActions
{
    public const string Login = "auth.login";
    public const string LoginFailed = "auth.login_failed";
    public const string Register = "auth.register";
    public const string PasswordChanged = "auth.password_changed";
    public const string PasswordReset = "user.password_reset";
    public const string UserSuspended = "user.suspended";
    public const string UserReactivated = "user.reactivated";
    public const string UserCreatedAtCounter = "user.created_at_counter";
    public const string AccountDeleted = "user.account_deleted";
    public const string StaffCreated = "staff.created";
    public const string StaffUpdated = "staff.updated";
    public const string InstitutionCreated = "institution.created";
    public const string InstitutionUpdated = "institution.updated";
    public const string DayCreated = "distribution.created";
    public const string DayUpdated = "distribution.updated";
    public const string DayClosedEarly = "distribution.closed_early";
    public const string DayCancelled = "distribution.cancelled";
    public const string DayAllocated = "distribution.allocated";
    public const string DayCompleted = "distribution.completed";
    public const string ApplicationByStaff = "application.created_by_staff";
    public const string Delivered = "application.delivered";
    public const string WaitlistSkipped = "application.waitlist_skipped";
    public const string AnnouncementSaved = "announcement.saved";
    public const string AnnouncementDeleted = "announcement.deleted";
    public const string SettingsUpdated = "settings.updated";
    public const string RetentionRun = "retention.anonymized";
    public const string ReportExported = "report.exported";
}
