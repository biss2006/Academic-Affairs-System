using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Jiaowu.Api.Infrastructure.Auth;

public sealed class StudentActivationTicketService(IDataProtectionProvider provider)
{
    private readonly ITimeLimitedDataProtector protector = provider
        .CreateProtector("Jiaowu.Auth.StudentActivation.v1").ToTimeLimitedDataProtector();

    public string Create(Guid studentId, long version) => protector.Protect(
        $"{studentId:D}|{version}|{Convert.ToHexString(RandomNumberGenerator.GetBytes(32))}",
        TimeSpan.FromHours(24));

    public bool Matches(string ticket, Guid studentId, long version)
    {
        try
        {
            var parts = protector.Unprotect(ticket).Split('|');
            return parts.Length == 3 && Guid.TryParse(parts[0], out var id) && id == studentId && long.TryParse(parts[1], out var issuedVersion) && issuedVersion == version;
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or ArgumentException)
        {
            return false;
        }
    }
}
