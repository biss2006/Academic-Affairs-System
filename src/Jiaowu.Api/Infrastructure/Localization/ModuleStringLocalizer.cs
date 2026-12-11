using System.Globalization;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Infrastructure.Localization;

internal sealed class ModuleStringLocalizer : IStringLocalizer<SharedResource>
{
    public LocalizedString this[string name]
    {
        get
        {
            var value = ModuleResourceCatalog.GetString(name, CultureInfo.CurrentUICulture);
            return new LocalizedString(name, value ?? name, resourceNotFound: value is null);
        }
    }

    public LocalizedString this[string name, params object[] arguments]
    {
        get
        {
            var message = this[name];
            return new LocalizedString(name,
                string.Format(CultureInfo.CurrentCulture, message.Value, arguments),
                message.ResourceNotFound);
        }
    }

    public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) =>
        ModuleResourceCatalog.GetStrings(CultureInfo.CurrentUICulture, includeParentCultures)
            .Select(pair => new LocalizedString(pair.Key, pair.Value));
}
