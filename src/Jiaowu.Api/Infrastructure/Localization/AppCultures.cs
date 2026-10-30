using System.Globalization;

namespace Jiaowu.Api.Infrastructure.Localization;

public static class AppCultures
{
    public const string Default = "zh-CN";
    public const string English = "en-US";

    public static IReadOnlyList<CultureInfo> Supported { get; } =
    [
        CultureInfo.GetCultureInfo(Default),
        CultureInfo.GetCultureInfo(English)
    ];

    public static string Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Default;
        var normalized = value.Replace('_', '-').Trim();
        if (normalized.Equals("zh", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("zh-CN", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("zh-Hans", StringComparison.OrdinalIgnoreCase))
            return Default;
        if (normalized.Equals("en", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("en-", StringComparison.OrdinalIgnoreCase))
            return English;
        return Default;
    }
}
