using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using WebPush;

namespace Jiaowu.Api.Infrastructure.Notifications;

public sealed class NotificationDeliveryOptions
{
    public const string SectionName = "NotificationDelivery";
    public int PollSeconds { get; set; } = 10;
    public int BatchSize { get; set; } = 100;
    public int MaxAttempts { get; set; } = 5;
    public EmailDeliveryOptions Email { get; set; } = new();
    public WebPushDeliveryOptions WebPush { get; set; } = new();
}

public sealed class EmailDeliveryOptions
{
    public bool Enabled { get; set; }
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public bool UseSsl { get; set; } = true;
    public string? UserName { get; set; }
    public string? Password { get; set; }
    public string FromAddress { get; set; } = string.Empty;
    public string FromName { get; set; } = "教务系统";
}

public sealed class WebPushDeliveryOptions
{
    public bool Enabled { get; set; }
    public string Subject { get; set; } = string.Empty;
    public string PublicKey { get; set; } = string.Empty;
    public string PrivateKey { get; set; } = string.Empty;
    public string[] AllowedEndpointHostSuffixes { get; set; } =
    [
        "fcm.googleapis.com",
        "push.services.mozilla.com",
        "updates.push.services.mozilla.com",
        "push.apple.com",
        "notify.windows.com"
    ];
}

public sealed class NotificationDeliveryWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<NotificationDeliveryOptions> options,
    ILogger<NotificationDeliveryWorker> logger) : BackgroundService
{
    private readonly NotificationDeliveryOptions settings = options.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(settings.PollSeconds));
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Notification delivery scan failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    internal async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var policy = await new NotificationSettings(db, options).ReadAsync(cancellationToken);
        await RecoverInterruptedDeliveriesAsync(db, cancellationToken);
        await PlanAsync(db, policy, cancellationToken);

        for (var index = 0; index < settings.BatchSize; index++)
        {
            var deliveryId = await ClaimNextAsync(db, policy.EmailEnabled, cancellationToken);
            if (!deliveryId.HasValue) break;
            await DeliverAsync(db, deliveryId.Value, policy, cancellationToken);
        }
    }

    private async Task PlanAsync(AppDbContext db, Jiaowu.Api.Domain.System.NotificationSystemSetting policy, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var notifications = await db.Notifications
            .Where(x => x.ExternalDeliveryPlannedAt == null)
            .OrderBy(x => x.CreatedAt)
            .Take(settings.BatchSize)
            .ToListAsync(cancellationToken);
        if (notifications.Count == 0) return;

        var userIds = notifications.Select(x => x.UserId).Distinct().ToArray();
        var users = await db.Users.AsNoTracking()
            .WhereIn(userIds, x => x.Id)
            .Select(x => new { x.Id, x.Email, x.EmailConfirmed })
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var preferences = await db.NotificationPreferences.AsNoTracking()
            .WhereIn(userIds, x => x.UserId)
            .ToDictionaryAsync(x => x.UserId, cancellationToken);
        var subscriptions = (await db.WebPushSubscriptions.AsNoTracking()
                .Where(x => x.ExpiresAt == null || x.ExpiresAt > now)
                .WhereIn(userIds, x => x.UserId)
                .ToListAsync(cancellationToken))
            .GroupBy(x => x.UserId)
            .ToDictionary(x => x.Key, x => x.ToArray());

        foreach (var notification in notifications)
        {
            preferences.TryGetValue(notification.UserId, out var preference);
            var nextAttemptAt = QuietHours.NextAllowedAt(now, preference);

            if (preference?.EmailEnabled == true)
            {
                users.TryGetValue(notification.UserId, out var user);
                if (!policy.EmailEnabled)
                    AddSuppressed(db, notification, NotificationChannel.Email,
                        "email-provider", "邮件投递服务尚未配置。", now);
                else if (user is null || !user.EmailConfirmed ||
                         string.IsNullOrWhiteSpace(user.Email))
                    AddSuppressed(db, notification, NotificationChannel.Email,
                        "email-missing", "账号没有已验证的邮箱。", now);
                else
                    AddPending(db, notification, NotificationChannel.Email,
                        Hash(user.Email.Trim().ToLowerInvariant()), null, nextAttemptAt);
            }

            if (preference?.WebPushEnabled == true)
            {
                if (!settings.WebPush.Enabled)
                    AddSuppressed(db, notification, NotificationChannel.WebPush,
                        "webpush-provider", "Web Push 服务尚未配置。", now);
                else if (!subscriptions.TryGetValue(notification.UserId, out var userSubscriptions) ||
                         userSubscriptions.Length == 0)
                    AddSuppressed(db, notification, NotificationChannel.WebPush,
                        "webpush-missing", "账号尚未订阅浏览器推送。", now);
                else
                    foreach (var subscription in userSubscriptions)
                        AddPending(db, notification, NotificationChannel.WebPush,
                            subscription.EndpointHash, subscription.Id, nextAttemptAt);
            }

            notification.ExternalDeliveryPlannedAt = now;
        }

        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    private static async Task RecoverInterruptedDeliveriesAsync(
        AppDbContext db,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var staleBefore = now.AddMinutes(-10);
        await db.NotificationDeliveries
            .Where(x => x.State == NotificationDeliveryState.Processing &&
                        x.LastAttemptAt < staleBefore)
            .ExecuteUpdateAsync(updates => updates
                .SetProperty(x => x.State, NotificationDeliveryState.Pending)
                .SetProperty(x => x.NextAttemptAt, now)
                .SetProperty(x => x.LastError, "上次投递进程中断，已自动恢复。"),
                cancellationToken);
    }

    private static void AddPending(
        AppDbContext db,
        Notification notification,
        NotificationChannel channel,
        string targetKey,
        Guid? subscriptionId,
        DateTime nextAttemptAt) =>
        db.NotificationDeliveries.Add(new NotificationDelivery
        {
            NotificationId = notification.Id,
            UserId = notification.UserId,
            Channel = channel,
            TargetKey = targetKey,
            WebPushSubscriptionId = subscriptionId,
            NextAttemptAt = nextAttemptAt
        });

    private static void AddSuppressed(
        AppDbContext db,
        Notification notification,
        NotificationChannel channel,
        string targetKey,
        string reason,
        DateTime now) =>
        db.NotificationDeliveries.Add(new NotificationDelivery
        {
            NotificationId = notification.Id,
            UserId = notification.UserId,
            Channel = channel,
            TargetKey = targetKey,
            State = NotificationDeliveryState.Suppressed,
            NextAttemptAt = now,
            LastError = reason
        });

    private static async Task<Guid?> ClaimNextAsync(
        AppDbContext db,
        bool emailEnabled,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var id = await db.NotificationDeliveries.AsNoTracking()
            .Where(x => x.State == NotificationDeliveryState.Pending &&
                        x.NextAttemptAt <= now && (emailEnabled || x.Channel != NotificationChannel.Email))
            .OrderBy(x => x.NextAttemptAt)
            .ThenBy(x => x.CreatedAt)
            .Select(x => (Guid?)x.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (!id.HasValue) return null;

        var claimed = await db.NotificationDeliveries
            .Where(x => x.Id == id && x.State == NotificationDeliveryState.Pending)
            .ExecuteUpdateAsync(updates => updates
                .SetProperty(x => x.State, NotificationDeliveryState.Processing)
                .SetProperty(x => x.LastAttemptAt, now)
                .SetProperty(x => x.AttemptCount, x => x.AttemptCount + 1),
                cancellationToken);
        return claimed == 1 ? id : null;
    }

    private async Task DeliverAsync(
        AppDbContext db,
        Guid deliveryId,
        Jiaowu.Api.Domain.System.NotificationSystemSetting policy,
        CancellationToken cancellationToken)
    {
        var delivery = await db.NotificationDeliveries
            .Include(x => x.Notification)
            .Include(x => x.WebPushSubscription)
            .SingleAsync(x => x.Id == deliveryId, cancellationToken);
        try
        {
            var (title, content) = await ResolveDeliveryTextAsync(db, delivery, cancellationToken);
            if (delivery.Channel == NotificationChannel.Email)
                await SendEmailAsync(db, delivery, policy, title, content, cancellationToken);
            else
                await SendWebPushAsync(delivery, title, content, cancellationToken);

            delivery.State = NotificationDeliveryState.Delivered;
            delivery.DeliveredAt = DateTime.UtcNow;
            delivery.LastError = null;
        }
        catch (WebPushException exception) when (
            exception.StatusCode is HttpStatusCode.Gone or HttpStatusCode.NotFound)
        {
            delivery.State = NotificationDeliveryState.Suppressed;
            delivery.LastError = "浏览器推送订阅已由推送服务注销。";
            if (delivery.WebPushSubscription is not null)
            {
                var subscriptionId = delivery.WebPushSubscription.Id;
                await db.NotificationDeliveries
                    .Where(x => x.Id != delivery.Id &&
                                x.WebPushSubscriptionId == subscriptionId &&
                                (x.State == NotificationDeliveryState.Pending ||
                                 x.State == NotificationDeliveryState.Processing))
                    .ExecuteUpdateAsync(updates => updates
                        .SetProperty(x => x.State, NotificationDeliveryState.Suppressed)
                        .SetProperty(x => x.LastError, "浏览器推送订阅已由推送服务注销。"),
                        cancellationToken);
                db.WebPushSubscriptions.Remove(delivery.WebPushSubscription);
            }
            logger.LogInformation(
                "Removed expired Web Push subscription after provider response {StatusCode}.",
                exception.StatusCode);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            delivery.LastError = SafeError(exception.Message);
            if (delivery.AttemptCount >= policy.MaxAttempts)
                delivery.State = NotificationDeliveryState.Failed;
            else
            {
                delivery.State = NotificationDeliveryState.Pending;
                delivery.NextAttemptAt = DateTime.UtcNow.Add(
                    RetryDelay(delivery.AttemptCount));
            }
            logger.LogWarning(exception,
                "Notification delivery {DeliveryId} attempt {AttemptCount} failed.",
                delivery.Id, delivery.AttemptCount);
        }
        await db.SaveChangesAsync(cancellationToken);
        db.ChangeTracker.Clear();
    }

    internal static async Task<(string Title, string Content)> ResolveDeliveryTextAsync(
        AppDbContext db, NotificationDelivery delivery, CancellationToken cancellationToken)
    {
        var translation = await (
            from preference in db.NotificationPreferences.AsNoTracking()
            join text in db.Set<NotificationTranslation>().AsNoTracking()
                on preference.DeliveryCulture equals text.Culture
            where preference.UserId == delivery.UserId && text.NotificationId == delivery.NotificationId
            select new { text.Title, text.Content })
            .SingleOrDefaultAsync(cancellationToken);
        return translation is not null
            ? (translation.Title, translation.Content)
            : (delivery.Notification!.Title, delivery.Notification.Content);
    }

    private async Task SendEmailAsync(
        AppDbContext db,
        NotificationDelivery delivery,
        Jiaowu.Api.Domain.System.NotificationSystemSetting policy,
        string title,
        string content,
        CancellationToken cancellationToken)
    {
        var email = await db.Users.AsNoTracking()
            .Where(x => x.Id == delivery.UserId && x.EmailConfirmed)
            .Select(x => x.Email)
            .SingleOrDefaultAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(email))
            throw new InvalidOperationException("账号没有已验证的邮箱。");

        using var message = new MailMessage
        {
            From = new MailAddress(policy.EmailFromAddress, policy.EmailFromName),
            Subject = HeaderValue(title),
            Body = content,
            IsBodyHtml = true
        };
        message.To.Add(email);
        using var client = new SmtpClient(settings.Email.Host, settings.Email.Port)
        {
            EnableSsl = settings.Email.UseSsl
        };
        if (!string.IsNullOrWhiteSpace(settings.Email.UserName))
            client.Credentials = new NetworkCredential(
                settings.Email.UserName, settings.Email.Password);
        await client.SendMailAsync(message, cancellationToken);
    }

    private async Task SendWebPushAsync(
        NotificationDelivery delivery,
        string title,
        string content,
        CancellationToken cancellationToken)
    {
        var subscription = delivery.WebPushSubscription ??
            throw new InvalidOperationException("浏览器推送订阅已经失效。");
        var payload = JsonSerializer.Serialize(new
        {
            title,
            body = PlainText(content),
            url = delivery.Notification!.LinkUrl ?? "/notifications",
            category = delivery.Notification.Category.ToString(),
            notificationId = delivery.Notification.Id
        });
        using var client = new WebPushClient();
        await client.SendNotificationAsync(
            new PushSubscription(subscription.Endpoint, subscription.P256dh, subscription.Auth),
            payload,
            new VapidDetails(
                settings.WebPush.Subject,
                settings.WebPush.PublicKey,
                settings.WebPush.PrivateKey),
            cancellationToken);
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))
            .ToLowerInvariant();

    private static string HeaderValue(string value) =>
        value.Replace('\r', ' ').Replace('\n', ' ').Trim();

    private static string PlainText(string value) =>
        WebUtility.HtmlDecode(Regex.Replace(value, "<[^>]+>", " "))
            .Replace("\u00a0", " ")
            .Trim();

    private static string SafeError(string value) =>
        value.Length <= 2000 ? value : value[..2000];

    private static TimeSpan RetryDelay(int attemptCount) => attemptCount switch
    {
        <= 1 => TimeSpan.FromMinutes(1),
        2 => TimeSpan.FromMinutes(5),
        3 => TimeSpan.FromMinutes(15),
        _ => TimeSpan.FromHours(1)
    };
}

internal static class QuietHours
{
    public static DateTime NextAllowedAt(
        DateTime utcNow,
        NotificationPreference? preference)
    {
        if (preference?.QuietHoursEnabled != true) return utcNow;
        TimeZoneInfo timeZone;
        try
        {
            timeZone = TimeZoneInfo.FindSystemTimeZoneById(preference.TimeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            timeZone = TimeZoneInfo.Utc;
        }
        catch (InvalidTimeZoneException)
        {
            timeZone = TimeZoneInfo.Utc;
        }

        var localNow = TimeZoneInfo.ConvertTimeFromUtc(utcNow, timeZone);
        var minute = localNow.Hour * 60 + localNow.Minute;
        var start = preference.QuietStartMinute;
        var end = preference.QuietEndMinute;
        var inQuietHours = start < end
            ? minute >= start && minute < end
            : minute >= start || minute < end;
        if (!inQuietHours) return utcNow;

        var endDate = start < end || minute < end
            ? localNow.Date
            : localNow.Date.AddDays(1);
        var localEnd = DateTime.SpecifyKind(
            endDate.AddMinutes(end), DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(localEnd, timeZone);
    }
}
