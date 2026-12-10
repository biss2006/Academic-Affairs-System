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
        var exact = Supported.FirstOrDefault(culture => culture.Name.Equals(normalized, StringComparison.OrdinalIgnoreCase));
        if (exact is not null) return exact.Name;

        var separator = normalized.IndexOf('-');
        var language = separator < 0 ? normalized : normalized[..separator];
        return Supported.FirstOrDefault(culture =>
            culture.TwoLetterISOLanguageName.Equals(language, StringComparison.OrdinalIgnoreCase))?.Name ?? Default;
    }
}
