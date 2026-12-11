using System.Globalization;
using System.Resources;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Infrastructure.Localization;

/// <summary>
/// Reads shared localized text in requests and in direct controller constructions.
/// </summary>
public static class SharedResourceText
{
    private static readonly ResourceManager ResourceManager = new(
        "Jiaowu.Api.Resources.Infrastructure.Localization.SharedResource",
        typeof(SharedResource).Assembly);

    public static string Get(string key, params object?[] arguments) =>
        Get(null, key, arguments);

    public static string GetDefault(string key, params object?[] arguments) =>
        Format(ResourceManager.GetString(key, CultureInfo.InvariantCulture) ?? key, CultureInfo.InvariantCulture, arguments);

    public static string GetForCulture(CultureInfo culture, string key, params object?[] arguments) =>
        Format(ResourceManager.GetString(key, culture) ?? key, culture, arguments);

    public static bool MatchesTranslation(string value, string key) =>
        AppCultures.Supported.Any(culture => string.Equals(
            value, ResourceManager.GetString(key, culture), StringComparison.OrdinalIgnoreCase));

    public static string Get(
        IStringLocalizer<SharedResource>? localizer,
        string key,
        params object?[] arguments)
    {
        var text = localizer is null
            ? ResourceManager.GetString(key, CultureInfo.CurrentUICulture) ?? key
            : localizer[key].Value;
        return Format(text, CultureInfo.CurrentCulture, arguments);
    }

    private static string Format(string template, CultureInfo culture, object?[] arguments) =>
        arguments.Length == 0 ? template : string.Format(culture, template, arguments);
}
