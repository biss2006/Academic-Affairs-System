using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Distributed;

namespace Jiaowu.Api.Infrastructure.Auth;

public enum LoginCaptchaKind
{
    Text,
    Slider,
    Click
}

public interface ILoginCaptchaService
{
    Task<LoginCaptchaChallenge> CreateAsync(string? deviceId, HttpContext context, CancellationToken cancellationToken);
    Task<string?> VerifyAsync(LoginCaptchaVerification verification, HttpContext context, CancellationToken cancellationToken);
    Task<bool> ConsumeProofAsync(string proof, string? deviceId, HttpContext context, CancellationToken cancellationToken);
}

public sealed class LoginCaptchaService(IDistributedCache cache) : ILoginCaptchaService
{
    private const int CaptchaLifetimeSeconds = 120;
    private static readonly char[] TextAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789".ToCharArray();
    private static readonly string[] ClickAlphabet = ["春", "夏", "秋", "冬", "山", "水", "云", "月", "书", "院"];

    public async Task<LoginCaptchaChallenge> CreateAsync(
        string? deviceId,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var kind = (LoginCaptchaKind)RandomNumberGenerator.GetInt32(0, 3);
        var id = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        var binding = CreateBinding(deviceId, context);
        var state = kind switch
        {
            LoginCaptchaKind.Text => CreateTextState(id, binding),
            LoginCaptchaKind.Slider => CreateSliderState(id, binding),
            _ => CreateClickState(id, binding)
        };
        await cache.SetStringAsync(
            ChallengeKey(id),
            JsonSerializer.Serialize(state),
            new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(CaptchaLifetimeSeconds)
            },
            cancellationToken);
        return new LoginCaptchaChallenge(
            state.Id,
            state.Kind.ToString(),
            CaptchaLifetimeSeconds,
            state.ImageSvg,
            state.Prompt);
    }

    public async Task<string?> VerifyAsync(
        LoginCaptchaVerification verification,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var cacheKey = ChallengeKey(verification.ChallengeId);
        var json = await cache.GetStringAsync(cacheKey, cancellationToken);
        await cache.RemoveAsync(cacheKey, cancellationToken);
        LoginCaptchaState? state;
        try { state = json is null ? null : JsonSerializer.Deserialize<LoginCaptchaState>(json); }
        catch (JsonException) { state = null; }
        if (state is null || !FixedEquals(state.Binding, CreateBinding(verification.DeviceId, context)))
            return null;

        var valid = state.Kind switch
        {
            LoginCaptchaKind.Text => FixedEquals(state.Answer, NormalizeText(verification.Text)),
            LoginCaptchaKind.Slider => verification.SliderX is not null && Math.Abs(state.SliderX!.Value - verification.SliderX.Value) <= 6,
            LoginCaptchaKind.Click => ClicksMatch(state.Clicks!, verification.Clicks),
            _ => false
        };
        if (!valid) return null;

        var proof = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await cache.SetStringAsync(
            ProofKey(proof),
            state.Binding,
            new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(CaptchaLifetimeSeconds)
            },
            cancellationToken);
        return proof;
    }

    public async Task<bool> ConsumeProofAsync(
        string proof,
        string? deviceId,
        HttpContext context,
        CancellationToken cancellationToken)
    {
        var cacheKey = ProofKey(proof);
        var binding = await cache.GetStringAsync(cacheKey, cancellationToken);
        await cache.RemoveAsync(cacheKey, cancellationToken);
        return binding is not null && FixedEquals(binding, CreateBinding(deviceId, context));
    }

    private static LoginCaptchaState CreateTextState(string id, string binding)
    {
        var text = string.Concat(Enumerable.Range(0, 5).Select(_ => TextAlphabet[RandomNumberGenerator.GetInt32(TextAlphabet.Length)]));
        var svg = $"<svg xmlns='http://www.w3.org/2000/svg' width='240' height='76' viewBox='0 0 240 76'><rect width='240' height='76' rx='8' fill='#f4f7fb'/><path d='M0 22 C50 8 105 44 240 17 M0 58 C72 30 150 74 240 46' stroke='#b9c9dd' stroke-width='2' fill='none'/><text x='120' y='51' text-anchor='middle' font-family='monospace' font-size='35' font-weight='700' letter-spacing='8' fill='#1f456c'>{text}</text></svg>";
        return new LoginCaptchaState(id, LoginCaptchaKind.Text, binding, NormalizeText(text), null, null, SvgDataUri(svg), "请输入图中的 5 位字符");
    }

    private static LoginCaptchaState CreateSliderState(string id, string binding)
    {
        var x = RandomNumberGenerator.GetInt32(54, 181);
        var hue = RandomNumberGenerator.GetInt32(185, 240);
        var svg = $"<svg xmlns='http://www.w3.org/2000/svg' width='280' height='132' viewBox='0 0 280 132'><defs><linearGradient id='g' x1='0' x2='1'><stop stop-color='hsl({hue} 62% 58%)'/><stop offset='1' stop-color='hsl({hue + 35} 70% 72%)'/></linearGradient></defs><rect width='280' height='132' rx='9' fill='url(#g)'/><path d='M0 98 Q58 60 111 93 T218 72 T280 82V132H0Z' fill='#ffffff55'/><circle cx='{x + 20}' cy='60' r='17' fill='#12395a66'/><rect x='{x}' y='42' width='40' height='36' rx='6' fill='#0d355666'/><text x='140' y='116' text-anchor='middle' font-family='sans-serif' font-size='13' fill='white'>将滑块拖到缺口处</text></svg>";
        return new LoginCaptchaState(id, LoginCaptchaKind.Slider, binding, string.Empty, x, null, SvgDataUri(svg), "拖动滑块，使拼图对准缺口");
    }

    private static LoginCaptchaState CreateClickState(string id, string binding)
    {
        var labels = ClickAlphabet.OrderBy(_ => RandomNumberGenerator.GetInt32(int.MaxValue)).Take(4).ToArray();
        var positions = new[] { (45, 42), (116, 48), (192, 43), (81, 98) };
        var targets = labels.Take(2).ToArray();
        var svgLabels = string.Join(string.Empty, labels.Select((label, index) =>
            $"<circle cx='{positions[index].Item1}' cy='{positions[index].Item2}' r='22' fill='#e7f1ff'/><text x='{positions[index].Item1}' y='{positions[index].Item2 + 8}' text-anchor='middle' font-size='23' fill='#164a7a'>{label}</text>"));
        var svg = $"<svg xmlns='http://www.w3.org/2000/svg' width='240' height='132' viewBox='0 0 240 132'><rect width='240' height='132' rx='9' fill='#f6f9fd'/><path d='M0 22H240M0 88H240' stroke='#d3e1f0'/>{svgLabels}</svg>";
        var clicks = targets.Select(target =>
        {
            var index = Array.IndexOf(labels, target);
            return new CaptchaPoint(positions[index].Item1, positions[index].Item2);
        }).ToArray();
        return new LoginCaptchaState(id, LoginCaptchaKind.Click, binding, string.Empty, null, clicks, SvgDataUri(svg), $"请依次点击「{targets[0]}」「{targets[1]}」");
    }

    private static bool ClicksMatch(IReadOnlyList<CaptchaPoint> expected, IReadOnlyList<CaptchaPoint>? actual) =>
        actual is { Count: 2 } && expected.Count == actual.Count && expected.Zip(actual).All(pair =>
            Math.Abs(pair.First.X - pair.Second.X) <= 18 && Math.Abs(pair.First.Y - pair.Second.Y) <= 18);

    private static string NormalizeText(string? value) => (value ?? string.Empty).Trim().ToUpperInvariant();

    private static string CreateBinding(string? deviceId, HttpContext context)
    {
        var input = $"{context.Connection.RemoteIpAddress}|{deviceId?.Trim() ?? string.Empty}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));
    }

    private static bool FixedEquals(string left, string right) =>
        CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(left), Encoding.UTF8.GetBytes(right));

    private static string SvgDataUri(string svg) => "data:image/svg+xml;base64," + Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));
    private static string ChallengeKey(string id) => $"auth:captcha:challenge:{id}";
    private static string ProofKey(string id) => $"auth:captcha:proof:{id}";
}

public sealed record LoginCaptchaChallenge(string Id, string Kind, int ExpiresInSeconds, string ImageSvg, string Prompt);
public sealed record LoginCaptchaVerification(string ChallengeId, string? DeviceId, string? Text, int? SliderX, IReadOnlyList<CaptchaPoint>? Clicks);
public sealed record CaptchaPoint(int X, int Y);
internal sealed record LoginCaptchaState(string Id, LoginCaptchaKind Kind, string Binding, string Answer, int? SliderX, IReadOnlyList<CaptchaPoint>? Clicks, string ImageSvg, string Prompt);
