using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Microsoft.AspNetCore.Identity;

namespace Jiaowu.Api.Modules.Sso.Application;

internal enum UnbindStatus { Removed, NoPassword, InvalidPassword, Failed }

internal sealed class SsoAccounts(UserManager<ApplicationUser> userManager, IAuthSessionService authSessionService)
{
    public async Task<ApplicationUser?> VerifyLocalAsync(string name, string password)
    {
        var user = await userManager.FindByNameAsync(name.Trim());
        if (user is null || !user.IsEnabled || await userManager.IsLockedOutAsync(user)) return null;
        return await CheckPasswordAsync(user, password) ? user : null;
    }

    private async Task<bool> CheckPasswordAsync(ApplicationUser user, string password)
    {
        if (await userManager.CheckPasswordAsync(user, password)) return true;
        await userManager.AccessFailedAsync(user);
        return false;
    }

    public async Task<UnbindStatus> UnbindAsync(ApplicationUser user, string password)
    {
        if (!await userManager.HasPasswordAsync(user)) return UnbindStatus.NoPassword;
        if (!await CheckPasswordAsync(user, password)) return UnbindStatus.InvalidPassword;
        var login = (await userManager.GetLoginsAsync(user))
            .SingleOrDefault(x => x.LoginProvider == SsoAuthSchemes.LoginProvider);
        if (login is null)
            return UnbindStatus.Removed;

        var result = await userManager.RemoveLoginAsync(
            user,
            login.LoginProvider,
            login.ProviderKey);
        if (!result.Succeeded)
            return UnbindStatus.Failed;

        await userManager.ResetAccessFailedCountAsync(user);
        return UnbindStatus.Removed;
    }

    public async Task<AuthSessionResult> StartSessionAsync(
        ApplicationUser user, bool nativeApp, CancellationToken cancellationToken)
    {
        var roles = await userManager.GetRolesAsync(user);
        return await authSessionService.CreateAsync(
            user,
            roles,
            nativeApp
                ? AuthenticationClientType.App
                : AuthenticationClientType.Web,
            cancellationToken);
    }
}
