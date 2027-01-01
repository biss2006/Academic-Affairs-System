using System.Security.Claims;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Identity;

namespace Jiaowu.Api.Modules.Sso.Application;

internal sealed class SsoIdentities(
    UserManager<ApplicationUser> userManager, SsoOptions options, SsoTickets tickets)
{
    public async Task<(ApplicationUser? User, string? Error)> ResolveAsync(
        ClaimsPrincipal principal, string subject, string? bindingIntent, CancellationToken cancellationToken)
    {
        ApplicationUser? user = null;
        if (!string.IsNullOrWhiteSpace(bindingIntent))
        {
            var targetUserId = await tickets.IntentUserAsync(bindingIntent, cancellationToken);
            user = targetUserId is null
                ? null
                : await userManager.FindByIdAsync(targetUserId);
            if (user is null)
                return (null, "binding_intent_expired");
            if (!user.IsEnabled || await userManager.IsLockedOutAsync(user))
                return (null, "account_disabled");

            var linkError = await LinkSsoIdentityAsync(user, subject);
            if (linkError is not null)
                return (null, linkError);
            await tickets.RemoveIntentAsync(bindingIntent, cancellationToken);
        }

        user ??= await userManager.FindByLoginAsync(
            SsoAuthSchemes.LoginProvider,
            subject);
        if (user is null && options.LinkExistingUsersByUserName)
        {
            var userName = principal.FindFirstValue(options.UserNameClaim)?.Trim();
            if (!string.IsNullOrWhiteSpace(userName))
            {
                user = await userManager.FindByNameAsync(userName);
                if (user is not null)
                {
                    var linkError = await LinkSsoIdentityAsync(user, subject);
                    if (linkError is not null)
                        return (null, linkError);
                }
            }
        }
        return (user, null);
    }

    public async Task<string?> LinkSsoIdentityAsync(
        ApplicationUser user,
        string subject, bool checkExistingLinks = false)
    {
        var subjectOwner = await userManager.FindByLoginAsync(
            SsoAuthSchemes.LoginProvider,
            subject);
        if (subjectOwner is not null && subjectOwner.Id != user.Id)
            return "identity_already_bound";
        if (subjectOwner is not null && !checkExistingLinks) return null;

        if ((await userManager.GetLoginsAsync(user)).Any(x =>
                x.LoginProvider == SsoAuthSchemes.LoginProvider &&
                x.ProviderKey != subject))
        {
            return "account_already_bound";
        }

        if (subjectOwner is not null) return null;
        var result = await userManager.AddLoginAsync(
            user,
            new UserLoginInfo(
                SsoAuthSchemes.LoginProvider,
                subject,
                options.DisplayName));
        if (result.Succeeded)
            return null;

        subjectOwner = await userManager.FindByLoginAsync(
            SsoAuthSchemes.LoginProvider,
            subject);
        return subjectOwner?.Id == user.Id ? null : "account_link_failed";
    }
}
