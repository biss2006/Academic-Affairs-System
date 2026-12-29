using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using static Jiaowu.Api.Modules.Notifications.Application.NotificationResult;

namespace Jiaowu.Api.Modules.Notifications.Application.Queries;

internal sealed class DeliveryQueries(AppDbContext db, CurrentUserScope current, NotificationDeliveryOptions deliverySettings)
{
    public async Task<NotificationResult> GetPreferences(CancellationToken cancellationToken)
    {
        var userId = current.UserId;
        var preference = await db.NotificationPreferences.AsNoTracking()
            .SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);
        var user = await db.Users.AsNoTracking()
            .Where(x => x.Id == userId)
            .Select(x => new { x.Email, x.EmailConfirmed })
            .SingleAsync(cancellationToken);
        var subscriptions = await db.WebPushSubscriptions.AsNoTracking()
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.LastSeenAt)
            .Select(x => new { x.Id, x.UserAgent, x.LastSeenAt, x.ExpiresAt })
            .ToListAsync(cancellationToken);
        var emailProviderEnabled = await db.NotificationSystemSettings.AsNoTracking()
            .Where(x => x.Id == NotificationSettings.SettingId).Select(x => (bool?)x.EmailEnabled)
            .SingleOrDefaultAsync(cancellationToken) ?? deliverySettings.Email.Enabled;
        return new Data(new
        {
            EmailEnabled = preference?.EmailEnabled ?? false,
            WebPushEnabled = preference?.WebPushEnabled ?? false,
            QuietHoursEnabled = preference?.QuietHoursEnabled ?? false,
            QuietStartMinute = preference?.QuietStartMinute ?? 22 * 60,
            QuietEndMinute = preference?.QuietEndMinute ?? 7 * 60,
            TimeZoneId = preference?.TimeZoneId ?? "Asia/Shanghai",
            DeliveryCulture = preference?.DeliveryCulture ?? AppCultures.Default,
            user.Email,
            user.EmailConfirmed,
            EmailProviderEnabled = emailProviderEnabled,
            WebPushProviderEnabled = deliverySettings.WebPush.Enabled,
            WebPushPublicKey = deliverySettings.WebPush.Enabled
                ? deliverySettings.WebPush.PublicKey
                : null,
            Subscriptions = subscriptions
        });
    }

    public async Task<NotificationResult> GetDeliveries(
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            return new Invalid(SharedResourceText.Get("Notifications.Messages.InvalidPagination"));
        var userId = current.UserId;
        var source = db.NotificationDeliveries.AsNoTracking()
            .Where(x => x.UserId == userId);
        var culture = AppCultures.Normalize(System.Globalization.CultureInfo.CurrentUICulture.Name);
        var total = await source.CountAsync(cancellationToken);
        var items = await source
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.NotificationId,
                Title = x.Notification!.Translations.Where(t => t.Culture == culture).Select(t => t.Title)
                    .FirstOrDefault() ?? x.Notification.Title,
                x.Channel,
                x.State,
                x.AttemptCount,
                x.NextAttemptAt,
                x.LastAttemptAt,
                x.DeliveredAt,
                x.LastError,
                x.CreatedAt
            })
            .ToListAsync(cancellationToken);
        return new Data(new { Items = items, Total = total, Page = page, PageSize = pageSize });
    }
}
