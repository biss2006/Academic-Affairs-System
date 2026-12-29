using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using static Jiaowu.Api.Modules.Notifications.Application.NotificationResult;
using static Jiaowu.Api.Modules.Notifications.Domain.NotificationRules;
using Jiaowu.Api.Modules.Notifications.Contracts;

namespace Jiaowu.Api.Modules.Notifications.Application.Commands;

internal sealed class PreferenceCommands(AppDbContext db, CurrentUserScope current)
{
    public async Task<NotificationResult> SavePreferences(
        SaveNotificationPreferenceRequest request,
        CancellationToken cancellationToken)
    {
        var deliveryCulture = AppCultures.Supported.FirstOrDefault(culture =>
            culture.Name.Equals(request.DeliveryCulture?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (request.DeliveryCulture is not null && deliveryCulture is null)
            return new Invalid(SharedResourceText.Get("Notifications.Messages.InvalidDeliveryCulture"));

        if (!ValidQuietHours(request.QuietStartMinute, request.QuietEndMinute))
            return new Invalid(SharedResourceText.Get("Notifications.Messages.InvalidQuietHours"));
        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(request.TimeZoneId);
        }
        catch (Exception exception) when (
            exception is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return new Invalid(SharedResourceText.Get("Notifications.Messages.InvalidTimeZone"));
        }

        var userId = current.UserId;
        var preference = await db.NotificationPreferences
            .SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);
        if (preference is null)
        {
            preference = new NotificationPreference { UserId = userId };
            db.NotificationPreferences.Add(preference);
        }
        preference.EmailEnabled = request.EmailEnabled;
        preference.WebPushEnabled = request.WebPushEnabled;
        preference.QuietHoursEnabled = request.QuietHoursEnabled;
        preference.QuietStartMinute = request.QuietStartMinute;
        preference.QuietEndMinute = request.QuietEndMinute;
        preference.TimeZoneId = request.TimeZoneId;
        if (deliveryCulture is not null)
            preference.DeliveryCulture = deliveryCulture.Name;
        preference.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return new Saved();
    }
}
