using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using static Jiaowu.Api.Modules.Notifications.Application.NotificationResult;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Jiaowu.Api.Modules.Notifications.Contracts;

namespace Jiaowu.Api.Modules.Notifications.Application.Commands;

internal sealed class PushCommands(AppDbContext db, CurrentUserScope current, NotificationDeliveryOptions deliverySettings)
{
    public async Task<NotificationResult> SavePushSubscription(
        SaveWebPushSubscriptionRequest request,
        string userAgent,
        CancellationToken cancellationToken)
    {
        if (!deliverySettings.WebPush.Enabled)
            return new Blocked(SharedResourceText.Get("Notifications.Messages.WebPushNotConfigured"));
        if (!TryValidatePushEndpoint(request.Endpoint, out var endpoint, out var error))
            return new Invalid(error!);
        if (request.P256dh.Length is < 20 or > 200 || request.Auth.Length is < 8 or > 100)
            return new Invalid(SharedResourceText.Get("Notifications.Messages.InvalidPushKeys"));
        if (request.ExpiresAt.HasValue && request.ExpiresAt <= DateTime.UtcNow)
            return new Invalid(SharedResourceText.Get("Notifications.Messages.PushSubscriptionExpired"));

        var userId = current.UserId;
        var endpointHash = Hash(endpoint!.AbsoluteUri);
        var subscription = await db.WebPushSubscriptions
            .SingleOrDefaultAsync(x => x.EndpointHash == endpointHash, cancellationToken);
        if (subscription is not null && subscription.UserId != userId)
        {
            await db.NotificationDeliveries
                .Where(x => x.WebPushSubscriptionId == subscription.Id &&
                            (x.State == NotificationDeliveryState.Pending ||
                             x.State == NotificationDeliveryState.Processing))
                .ExecuteUpdateAsync(updates => updates
                    .SetProperty(x => x.State, NotificationDeliveryState.Suppressed)
                    .SetProperty(x => x.LastError,
                        "浏览器推送订阅已绑定到其他账号。"), cancellationToken);
            db.WebPushSubscriptions.Remove(subscription);
            await db.SaveChangesAsync(cancellationToken);
            subscription = null;
        }
        if (subscription is null)
        {
            subscription = new WebPushSubscription
            {
                UserId = userId,
                Endpoint = endpoint.AbsoluteUri,
                EndpointHash = endpointHash,
                P256dh = request.P256dh,
                Auth = request.Auth
            };
            db.WebPushSubscriptions.Add(subscription);
        }
        else
        {
            subscription.P256dh = request.P256dh;
            subscription.Auth = request.Auth;
        }
        subscription.UserAgent = userAgent[..Math.Min(userAgent.Length, 500)];
        subscription.ExpiresAt = request.ExpiresAt;
        subscription.LastSeenAt = DateTime.UtcNow;
        subscription.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return new Data(new { subscription.Id, subscription.LastSeenAt });
    }

    public async Task<NotificationResult> DeletePushSubscription(
        Guid id,
        CancellationToken cancellationToken)
    {
        var userId = current.UserId;
        var subscription = await db.WebPushSubscriptions.SingleOrDefaultAsync(
            x => x.Id == id && x.UserId == userId, cancellationToken);
        if (subscription is null) return new Missing();
        db.WebPushSubscriptions.Remove(subscription);
        await db.SaveChangesAsync(cancellationToken);
        return new Saved();
    }

    private bool TryValidatePushEndpoint(
        string value,
        out Uri? endpoint,
        out string? error)
    {
        endpoint = null;
        error = null;
        if (!Uri.TryCreate(value, UriKind.Absolute, out endpoint) ||
            endpoint.Scheme != Uri.UriSchemeHttps ||
            (!endpoint.IsDefaultPort && endpoint.Port != 443))
        {
            error = "推送端点必须使用标准 HTTPS 地址。";
            return false;
        }
        if (IPAddress.TryParse(endpoint.Host, out _) ||
            endpoint.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) ||
            endpoint.Host.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
        {
            error = "推送端点不能指向本机或 IP 地址。";
            return false;
        }
        var endpointHost = endpoint.Host;
        var allowed = deliverySettings.WebPush.AllowedEndpointHostSuffixes.Any(suffix =>
            endpointHost.Equals(suffix, StringComparison.OrdinalIgnoreCase) ||
            endpointHost.EndsWith($".{suffix}", StringComparison.OrdinalIgnoreCase));
        if (!allowed)
        {
            error = "该浏览器推送服务域名未被服务器允许。";
            return false;
        }
        return true;
    }

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)))
            .ToLowerInvariant();
}
