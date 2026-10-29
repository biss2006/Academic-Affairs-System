using Fido2NetLib;

namespace Jiaowu.Api.Infrastructure.Auth;

public sealed class PasskeyOptions
{
    public const string SectionName = "Passkeys";
    public bool Enabled { get; set; }
    public string RelyingPartyId { get; set; } = "localhost";
    public string RelyingPartyName { get; set; } = "教务系统";
    public string[] Origins { get; set; } = [];
    public int ChallengeMinutes { get; set; } = 5;
    public int MaximumCredentialsPerUser { get; set; } = 10;

    public Fido2Configuration CreateConfiguration() => new()
    {
        RPID = RelyingPartyId.Trim(),
        RPName = RelyingPartyName.Trim(),
        Origins = Origins.Select(x => x.Trim().TrimEnd('/'))
            .Where(x => x.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase),
        Timeout = (uint)TimeSpan.FromMinutes(ChallengeMinutes).TotalMilliseconds,
        ChallengeSize = 32
    };

    public void Validate()
    {
        if (!Enabled) return;
        if (string.IsNullOrWhiteSpace(RelyingPartyId) ||
            string.IsNullOrWhiteSpace(RelyingPartyName) || Origins.Length == 0)
            throw new InvalidOperationException(
                "启用 Passkey 时必须配置 Passkeys:RelyingPartyId、RelyingPartyName 和 Origins。");
        if (RelyingPartyId.Contains("://", StringComparison.Ordinal) ||
            RelyingPartyId.Contains('/') || RelyingPartyId.Contains(':'))
            throw new InvalidOperationException("Passkey RP ID 只能填写域名，不能包含协议、端口或路径。");
        if (ChallengeMinutes is < 1 or > 10 || MaximumCredentialsPerUser is < 1 or > 20)
            throw new InvalidOperationException("Passkey 挑战时间或单用户凭证上限超出允许范围。");
        foreach (var origin in Origins)
        {
            if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
                uri.Scheme is not ("http" or "https") ||
                uri.AbsolutePath != "/" || uri.Query.Length > 0 ||
                uri.Fragment.Length > 0 || uri.UserInfo.Length > 0)
                throw new InvalidOperationException($"Passkey Origin 无效：{origin}");
            var isLoopback = uri.IsLoopback ||
                string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase);
            if (!string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase) &&
                !isLoopback)
                throw new InvalidOperationException($"Passkey Origin 必须使用 HTTPS：{origin}");
            if (!string.Equals(uri.Host, RelyingPartyId, StringComparison.OrdinalIgnoreCase) &&
                !uri.Host.EndsWith('.' + RelyingPartyId,
                    StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException(
                    $"Passkey Origin {origin} 不属于 RP ID {RelyingPartyId}。");
        }
    }
}
