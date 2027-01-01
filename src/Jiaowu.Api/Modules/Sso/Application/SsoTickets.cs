using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Caching.Distributed;

namespace Jiaowu.Api.Modules.Sso.Application;

internal sealed record SsoBindingTicket(
    string Subject,
    string ExternalUserName,
    string? NativeState = null);
internal sealed record SsoExchangeTicket(Guid UserId, string? NativeState);

internal sealed class SsoTickets(IDistributedCache cache)
{
    private static string ExchangeCacheKey(string code) => $"sso:exchange:{code}";

    private static string BindingCacheKey(string code) => $"sso:binding:{code}";

    private static string BindingIntentCacheKey(string code) =>
        $"sso:binding-intent:{code}";

    public Task<string?> IntentUserAsync(string code, CancellationToken ct) =>
        cache.GetStringAsync(BindingIntentCacheKey(code), ct);

    public Task RemoveIntentAsync(string code, CancellationToken ct) =>
        cache.RemoveAsync(BindingIntentCacheKey(code), ct);

    public Task RemoveBindingAsync(string code, CancellationToken ct) =>
        cache.RemoveAsync(BindingCacheKey(code), ct);

    public Task<string> IssueIntentAsync(Guid userId, CancellationToken ct) =>
        StoreAsync(BindingIntentCacheKey, userId.ToString("D"), TimeSpan.FromMinutes(5), ct);

    public Task<string> IssueBindingAsync(SsoBindingTicket ticket, CancellationToken ct) =>
        StoreAsync(BindingCacheKey, JsonSerializer.Serialize(ticket), TimeSpan.FromMinutes(5), ct);

    public Task<string> IssueExchangeAsync(SsoExchangeTicket ticket, CancellationToken ct) =>
        StoreAsync(ExchangeCacheKey, JsonSerializer.Serialize(ticket), TimeSpan.FromMinutes(2), ct);

    private async Task<string> StoreAsync(Func<string, string> key, string value, TimeSpan lifetime, CancellationToken ct)
    {
        var code = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        await cache.SetStringAsync(key(code), value, new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = lifetime
        }, ct);
        return code;
    }

    public Task<SsoBindingTicket?> ReadBindingTicketAsync(string code, CancellationToken ct) =>
        ReadAsync<SsoBindingTicket>(BindingCacheKey(code), ct);

    public async Task<SsoExchangeTicket?> TakeExchangeAsync(string code, string? nativeState, CancellationToken ct)
    {
        var key = ExchangeCacheKey(code);
        var ticket = await ReadAsync<SsoExchangeTicket>(key, ct);
        if (ticket is null || !NativeStateMatches(ticket.NativeState, nativeState)) return null;
        await cache.RemoveAsync(key, ct);
        return ticket;
    }

    private async Task<T?> ReadAsync<T>(string key, CancellationToken ct) where T : class
    {
        var json = await cache.GetStringAsync(key, ct);
        if (json is null) return null;
        try
        {
            return JsonSerializer.Deserialize<T>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static bool IsValidNativeState(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length is >= 32 and <= 200;

    public static bool NativeStateMatches(string? expected, string? actual) =>
        expected is null
            ? string.IsNullOrWhiteSpace(actual)
            : IsValidNativeState(actual) &&
              CryptographicOperations.FixedTimeEquals(
                  System.Text.Encoding.UTF8.GetBytes(expected),
                  System.Text.Encoding.UTF8.GetBytes(actual!));
}
