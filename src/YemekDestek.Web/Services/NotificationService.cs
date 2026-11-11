using Microsoft.EntityFrameworkCore;
using YemekDestek.Web.Data;
using YemekDestek.Web.Domain;

namespace YemekDestek.Web.Services;

public record NotificationMessage(string UserId, string Title, string Body, string? Link = null);

/// <summary>Delivery channel for text messages. Swap the registration for a real provider once one is contracted.</summary>
public interface ISmsSender
{
    Task SendAsync(string phoneNumber, string text, CancellationToken ct = default);
}

public class NullSmsSender(ILogger<NullSmsSender> logger) : ISmsSender
{
    public Task SendAsync(string phoneNumber, string text, CancellationToken ct = default)
    {
        logger.LogInformation("SMS provider not configured; message of {Length} characters not sent.", text.Length);
        return Task.CompletedTask;
    }
}

public class NotificationService(AppDbContext db, ISmsSender sms, TimeProvider clock, ILogger<NotificationService> logger)
{
    /// <summary>Stores in-app notifications and, when enabled, mirrors them as SMS. Failures never break the calling operation.</summary>
    public async Task SendAsync(IReadOnlyCollection<NotificationMessage> messages, CancellationToken ct = default)
    {
        if (messages.Count == 0) return;
        var now = clock.GetUtcNow().UtcDateTime;

        db.Notifications.AddRange(messages.Select(m => new Notification
        {
            UserId = m.UserId,
            Title = m.Title,
            Body = m.Body,
            Link = m.Link,
            CreatedAt = now
        }));
        await db.SaveChangesAsync(ct);

        var smsEnabled = await db.SystemSettings.Select(s => s.SmsEnabled).FirstOrDefaultAsync(ct);
        if (!smsEnabled) return;

        var userIds = messages.Select(m => m.UserId).Distinct().ToList();
        var phones = await db.Users.Where(u => userIds.Contains(u.Id) && u.PhoneNumber != null && u.AnonymizedAt == null)
            .ToDictionaryAsync(u => u.Id, u => u.PhoneNumber!, ct);

        foreach (var m in messages)
        {
            if (!phones.TryGetValue(m.UserId, out var phone)) continue;
            try
            {
                await sms.SendAsync(phone, $"{m.Title}: {m.Body}", ct);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "SMS delivery failed for notification.");
            }
        }
    }

    public Task SendAsync(NotificationMessage message, CancellationToken ct = default) => SendAsync([message], ct);
}
