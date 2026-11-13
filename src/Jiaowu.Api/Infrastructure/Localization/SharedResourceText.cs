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

    public static string Get(
        IStringLocalizer<SharedResource>? localizer,
        string key,
        params object[] arguments)
    {
        if (localizer is not null)
            return localizer[key, arguments].Value;

        var format = ResourceManager.GetString(key, CultureInfo.CurrentUICulture) ?? key;
        return arguments.Length == 0
            ? format
            : string.Format(CultureInfo.CurrentCulture, format, arguments);
    }
}
