using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Jiaowu.Api.Infrastructure.Auth;

public interface IPasskeyCeremonyStore
{
    Task<string> CreateAsync(
        PasskeyCeremony ceremony,
        CancellationToken cancellationToken = default);
    Task<PasskeyCeremony?> TakeAsync(
        string ceremonyId,
        CancellationToken cancellationToken = default);
}

public sealed record PasskeyCeremony(
    PasskeyCeremonyKind Kind,
    Guid? UserId,
    bool IsNativeApp,
    string? FriendlyName,
    string OptionsJson);

public enum PasskeyCeremonyKind
{
    Registration = 1,
    Authentication = 2
}

public sealed class PasskeyCeremonyStore(
    AppDbContext db,
    IOptions<PasskeyOptions> options) : IPasskeyCeremonyStore
{
    private const string KeyPrefix = "jiaowu:passkey-ceremony:";
    private readonly TimeSpan _lifetime = TimeSpan.FromMinutes(
        options.Value.ChallengeMinutes);

    public async Task<string> CreateAsync(
        PasskeyCeremony ceremony,
        CancellationToken cancellationToken = default)
    {
        var ceremonyId = WebEncoders.Base64UrlEncode(
            RandomNumberGenerator.GetBytes(32));
        var now = DateTime.UtcNow;
        await db.PasskeyCeremonyStates.Where(x => x.ExpiresAt < now.AddDays(-1))
            .ExecuteDeleteAsync(cancellationToken);
        db.PasskeyCeremonyStates.Add(new PasskeyCeremonyState
        {
            TokenHash = Hash(ceremonyId),
            PayloadJson = JsonSerializer.Serialize(ceremony),
            CreatedAt = now,
            ExpiresAt = now.Add(_lifetime)
        });
        await db.SaveChangesAsync(cancellationToken);
        return ceremonyId;
    }

    public async Task<PasskeyCeremony?> TakeAsync(
        string ceremonyId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(ceremonyId) || ceremonyId.Length > 100)
            return null;
        var hash = Hash(ceremonyId);
        var now = DateTime.UtcNow;
        var consumed = await db.PasskeyCeremonyStates
            .Where(x => x.TokenHash == hash &&
                        x.ConsumedAt == null && x.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.ConsumedAt, now), cancellationToken);
        if (consumed != 1) return null;
        var json = await db.PasskeyCeremonyStates.AsNoTracking()
            .Where(x => x.TokenHash == hash)
            .Select(x => x.PayloadJson)
            .SingleAsync(cancellationToken);
        return JsonSerializer.Deserialize<PasskeyCeremony>(json);
    }

    private static string Hash(string ceremonyId) => Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(KeyPrefix + ceremonyId)))
        .ToLowerInvariant();
}
