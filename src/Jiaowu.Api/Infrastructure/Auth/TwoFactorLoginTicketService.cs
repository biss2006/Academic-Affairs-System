using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;

namespace Jiaowu.Api.Infrastructure.Auth;

public interface ITwoFactorLoginTicketService
{
    string Create(Guid userId, bool isNativeApp);
    bool TryRead(string ticket, out Guid userId, out bool isNativeApp);
}

public sealed class TwoFactorLoginTicketService(IDataProtectionProvider provider)
    : ITwoFactorLoginTicketService
{
    private readonly ITimeLimitedDataProtector _protector = provider
        .CreateProtector("Jiaowu.Auth.TwoFactorLogin.v1")
        .ToTimeLimitedDataProtector();

    public string Create(Guid userId, bool isNativeApp)
    {
        var payload = $"{userId:D}|{(isNativeApp ? 1 : 0)}|{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}";
        return _protector.Protect(payload, TimeSpan.FromMinutes(5));
    }

    public bool TryRead(string ticket, out Guid userId, out bool isNativeApp)
    {
        userId = Guid.Empty;
        isNativeApp = false;
        try
        {
            var parts = _protector.Unprotect(ticket).Split('|');
            if (parts.Length != 3 || !Guid.TryParse(parts[0], out userId) ||
                (parts[1] != "0" && parts[1] != "1")) return false;
            isNativeApp = parts[1] == "1";
            return true;
        }
        catch (CryptographicException) { return false; }
    }
}
