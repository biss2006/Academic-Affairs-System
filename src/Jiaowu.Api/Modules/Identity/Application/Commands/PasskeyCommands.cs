using System.Security.Cryptography;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Identity.Application.Commands;

internal abstract record PasskeyResult
{
    internal sealed record InvalidCeremony : PasskeyResult;
    internal sealed record InvalidCredential : PasskeyResult;
    internal sealed record Denied : PasskeyResult;
    internal sealed record Registered(PasskeyCredential Credential) : PasskeyResult;
    internal sealed record Authenticated(AuthSessionResult Session) : PasskeyResult;
}

internal sealed class PasskeyCommands(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    IFido2 fido2,
    IPasskeyCeremonyStore ceremonies,
    IAuthSessionService authSessionService)
{
    public async Task<PasskeyResult> RegisterAsync(Guid? userId, string ceremonyId,
        AuthenticatorAttestationRawResponse response, CancellationToken cancellationToken)
    {
        var ceremony = await ceremonies.TakeAsync(ceremonyId, cancellationToken);
        if (userId is null || ceremony is not
            {
                Kind: PasskeyCeremonyKind.Registration,
                UserId: not null
            } || ceremony.UserId != userId)
            return new PasskeyResult.InvalidCeremony();

        try
        {
            var result = await fido2.MakeNewCredentialAsync(new MakeNewCredentialParams
            {
                AttestationResponse = response,
                OriginalOptions = CredentialCreateOptions.FromJson(ceremony.OptionsJson),
                IsCredentialIdUniqueToUserCallback = async (args, token) =>
                    !await db.PasskeyCredentials.AsNoTracking().AnyAsync(
                        x => x.CredentialIdHash == Hash(args.CredentialId), token)
            }, cancellationToken);
            var credential = new PasskeyCredential
            {
                UserId = userId.Value,
                CredentialId = WebEncoders.Base64UrlEncode(result.Id),
                CredentialIdHash = Hash(result.Id),
                PublicKey = result.PublicKey,
                SignatureCounter = result.SignCount,
                FriendlyName = ceremony.FriendlyName ?? "Passkey",
                Transports = result.Transports.Length == 0
                    ? null
                    : string.Join(',', result.Transports.Select(x => x.ToString())),
                IsBackupEligible = result.IsBackupEligible,
                IsBackedUp = result.IsBackedUp
            };
            db.PasskeyCredentials.Add(credential);
            await db.SaveChangesAsync(cancellationToken);
            return new PasskeyResult.Registered(credential);
        }
        catch (Fido2VerificationException)
        {
            return new PasskeyResult.InvalidCredential();
        }
    }

    public async Task<PasskeyResult> AuthenticateAsync(string ceremonyId,
        AuthenticatorAssertionRawResponse response, CancellationToken cancellationToken)
    {
        var ceremony = await ceremonies.TakeAsync(ceremonyId, cancellationToken);
        if (ceremony is not { Kind: PasskeyCeremonyKind.Authentication })
            return new PasskeyResult.InvalidCeremony();
        if (response.RawId is not { Length: > 0 })
            return new PasskeyResult.InvalidCredential();
        var hash = Hash(response.RawId);
        var credential = await db.PasskeyCredentials.Include(x => x.User)
            .SingleOrDefaultAsync(x => x.CredentialIdHash == hash, cancellationToken);
        var user = credential?.User;
        if (credential is null || user is null || !user.IsEnabled ||
            (ceremony.UserId.HasValue && ceremony.UserId != user.Id) ||
            await userManager.IsLockedOutAsync(user))
            return new PasskeyResult.Denied();

        try
        {
            var result = await fido2.MakeAssertionAsync(new MakeAssertionParams
            {
                AssertionResponse = response,
                OriginalOptions = AssertionOptions.FromJson(ceremony.OptionsJson),
                StoredPublicKey = credential.PublicKey,
                StoredSignatureCounter = credential.SignatureCounter,
                IsUserHandleOwnerOfCredentialIdCallback = (args, _) =>
                    Task.FromResult(
                        args.CredentialId.SequenceEqual(
                            WebEncoders.Base64UrlDecode(credential.CredentialId)) &&
                        args.UserHandle is { Length: > 0 } &&
                        args.UserHandle.SequenceEqual(user.Id.ToByteArray()))
            }, cancellationToken);
            var now = DateTime.UtcNow;
            await db.PasskeyCredentials.Where(x => x.Id == credential.Id)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.SignatureCounter,
                        x => x.SignatureCounter < result.SignCount
                            ? result.SignCount
                            : x.SignatureCounter)
                    .SetProperty(x => x.IsBackedUp, result.IsBackedUp)
                    .SetProperty(x => x.LastUsedAt, now), cancellationToken);
            await userManager.ResetAccessFailedCountAsync(user);
            user.LastLoginAt = now;
            await db.SaveChangesAsync(cancellationToken);
            var roles = await userManager.GetRolesAsync(user);
            var session = await authSessionService.CreateAsync(
                user,
                roles,
                ceremony.IsNativeApp
                    ? AuthenticationClientType.App
                    : AuthenticationClientType.Web,
                cancellationToken);
            return new PasskeyResult.Authenticated(session);
        }
        catch (Fido2VerificationException)
        {
            return new PasskeyResult.Denied();
        }
    }

    public async Task<bool> RenameAsync(Guid id, Guid? userId, string friendlyName, CancellationToken cancellationToken)
    {
        var credential = await db.PasskeyCredentials.SingleOrDefaultAsync(
            x => x.Id == id && x.UserId == userId, cancellationToken);
        if (credential is null) return false;
        credential.FriendlyName = friendlyName.Trim();
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteAsync(Guid id, Guid userId, CancellationToken cancellationToken)
    {
        var credential = await db.PasskeyCredentials.SingleOrDefaultAsync(
            x => x.Id == id && x.UserId == userId, cancellationToken);
        if (credential is null) return false;
        db.PasskeyCredentials.Remove(credential);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static string Hash(byte[] credentialId) =>
        Convert.ToHexString(SHA256.HashData(credentialId)).ToLowerInvariant();
}
