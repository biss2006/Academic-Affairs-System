using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Jiaowu.Licensing;

public sealed record LicensePayload(string MachineCode, DateTime IssuedAtUtc, DateTime ExpiresAtUtc, string Type, string? MaintenanceOrganization = null);

public static class LicenseCryptography
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static string CreateCode(LicensePayload payload, string privateKeyPem)
    {
        using var rsa = RSA.Create();
        rsa.ImportFromPem(privateKeyPem);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
        var signature = rsa.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        return $"J1.{Base64UrlEncode(bytes)}.{Base64UrlEncode(signature)}";
    }

    public static bool TryVerify(string code, string publicKeyPem, out LicensePayload? payload)
    {
        payload = null;
        try
        {
            var parts = code.Trim().Split('.');
            if (parts.Length != 3 || parts[0] != "J1") return false;
            var bytes = Base64UrlDecode(parts[1]);
            var signature = Base64UrlDecode(parts[2]);
            using var rsa = RSA.Create();
            rsa.ImportFromPem(publicKeyPem);
            if (!rsa.VerifyData(bytes, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss)) return false;
            payload = JsonSerializer.Deserialize<LicensePayload>(bytes, JsonOptions);
            return payload is not null;
        }
        catch (Exception exception) when (exception is FormatException or CryptographicException or JsonException or ArgumentException)
        {
            return false;
        }
    }

    public static string GetMachineCode()
    {
        var identity = Environment.GetEnvironmentVariable("JIAOWU_LICENSE_MACHINE_ID");
        if (string.IsNullOrWhiteSpace(identity)) identity = ReadPlatformMachineId();
        if (string.IsNullOrWhiteSpace(identity)) identity = Environment.MachineName;
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes($"jiaowu-license-v1|{identity.Trim()}"));
        var encoded = Convert.ToHexString(digest.AsSpan(0, 12));
        return $"JW-{encoded[..6]}-{encoded[6..12]}-{encoded[12..18]}-{encoded[18..]}";
    }

    private static string? ReadPlatformMachineId()
    {
        if (OperatingSystem.IsLinux())
        {
            foreach (var path in new[] { "/etc/machine-id", "/var/lib/dbus/machine-id" })
                if (File.Exists(path)) return File.ReadAllText(path).Trim();
        }
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
                return key?.GetValue("MachineGuid") as string;
            }
            catch (UnauthorizedAccessException) { }
        }
        return null;
    }

    private static string Base64UrlEncode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string value)
    {
        var normalized = value.Replace('-', '+').Replace('_', '/');
        normalized += (normalized.Length % 4) switch { 2 => "==", 3 => "=", 0 => "", _ => throw new FormatException("Invalid base64url value.") };
        return Convert.FromBase64String(normalized);
    }
}
