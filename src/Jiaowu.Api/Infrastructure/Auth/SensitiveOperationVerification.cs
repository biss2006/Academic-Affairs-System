using Jiaowu.Api.Domain.Identity;
using Microsoft.AspNetCore.Identity;

namespace Jiaowu.Api.Infrastructure.Auth;

internal static class SensitiveOperationVerification
{
    public static async Task<bool> PasswordAsync(UserManager<ApplicationUser> manager, ApplicationUser user, string password)
    {
        if (!user.IsEnabled || await manager.IsLockedOutAsync(user)) return false;
        if (!await manager.CheckPasswordAsync(user, password))
        {
            await manager.AccessFailedAsync(user);
            return false;
        }
        await manager.ResetAccessFailedCountAsync(user);
        return true;
    }

    public static async Task<bool> TotpAsync(UserManager<ApplicationUser> manager, ApplicationUser user, string code)
    {
        if (!user.IsEnabled || await manager.IsLockedOutAsync(user)) return false;
        if (!await manager.VerifyTwoFactorTokenAsync(user, TokenOptions.DefaultAuthenticatorProvider, code))
        {
            await manager.AccessFailedAsync(user);
            return false;
        }
        await manager.ResetAccessFailedCountAsync(user);
        return true;
    }
}
