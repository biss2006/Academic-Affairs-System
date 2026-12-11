using System.Globalization;
using System.Resources;

namespace Jiaowu.Api.Infrastructure.Localization;

internal static class ModuleResourceCatalog
{
    private const string ResourcePrefix = "Jiaowu.Api.Resources.Infrastructure.Localization.Modules.";

    internal static IReadOnlyList<ResourceManager> Managers { get; } =
        typeof(SharedResource).Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal) &&
                           name.EndsWith(".resources", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(name => new ResourceManager(name[..^".resources".Length], typeof(SharedResource).Assembly))
            .ToArray();

    private static readonly IReadOnlyDictionary<string, ResourceManager> Owners = BuildOwners();

    internal static string? GetString(string key, CultureInfo culture) =>
        Owners.TryGetValue(key, out var manager) ? manager.GetString(key, culture) : null;

    internal static IEnumerable<KeyValuePair<string, string>> GetStrings(
        CultureInfo culture, bool includeParentCultures)
    {
        foreach (var (key, manager) in Owners.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            var value = includeParentCultures
                ? manager.GetString(key, culture)
                : manager.GetResourceSet(culture, true, false)?.GetString(key);
            if (value is not null) yield return new(key, value);
        }
    }

    private static IReadOnlyDictionary<string, ResourceManager> BuildOwners()
    {
        if (Managers.Count == 0)
            throw new InvalidOperationException("No module localization resources were embedded.");
        var owners = new Dictionary<string, ResourceManager>(StringComparer.Ordinal);
        foreach (var manager in Managers)
        {
            var entries = manager.GetResourceSet(CultureInfo.InvariantCulture, true, false)
                ?? throw new InvalidOperationException($"Missing default resources for {manager.BaseName}.");
            var enumerator = entries.GetEnumerator();
            while (enumerator.MoveNext())
            {
                var key = (string)enumerator.Key;
                if (!owners.TryAdd(key, manager))
                    throw new InvalidOperationException($"Duplicate localization key {key}.");
            }
        }
        return owners;
    }
}
