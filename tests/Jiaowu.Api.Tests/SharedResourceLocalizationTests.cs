using System.Globalization;
using System.Resources;
using System.Text;
using System.Text.RegularExpressions;
using Jiaowu.Api.Infrastructure.Localization;

namespace Jiaowu.Api.Tests;

public sealed class SharedResourceLocalizationTests
{
    private static readonly ResourceManager Resources = new(
        "Jiaowu.Api.Resources.Infrastructure.Localization.SharedResource",
        typeof(SharedResource).Assembly);

    [Fact]
    public void CatalogsHaveMatchingSemanticKeysAndFormatArguments()
    {
        var reference = Resources.GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
        var keys = GetKeys(reference);
        var formats = new Dictionary<string, string[]>(StringComparer.Ordinal);

        foreach (var key in keys)
        {
            Assert.Matches(@"\A[A-Z][A-Za-z0-9]*(\.[A-Z][A-Za-z0-9]*)+\z", key);
            formats.Add(key, GetFormatArguments(GetMessage(reference, key)));
        }

        foreach (var culture in AppCultures.Supported.Where(culture => culture.Name != AppCultures.Default))
        {
            var translated = Resources.GetResourceSet(culture, true, false);
            Assert.NotNull(translated);
            Assert.Equal(keys, GetKeys(translated));
            foreach (var key in keys)
                Assert.Equal(formats[key], GetFormatArguments(GetMessage(translated, key)));
        }
    }

    private static string[] GetKeys(ResourceSet resources)
    {
        var keys = new List<string>();
        var entries = resources.GetEnumerator();
        while (entries.MoveNext())
            keys.Add((string)entries.Key);
        return keys.Order(StringComparer.Ordinal).ToArray();
    }

    private static string GetMessage(ResourceSet resources, string key)
    {
        var text = resources.GetString(key);
        Assert.False(string.IsNullOrWhiteSpace(text), $"Resource {key} must have a translation.");
        Assert.DoesNotMatch(@"\A[A-Z][A-Za-z0-9]*(\.[A-Z][A-Za-z0-9]*)+\z", text);
        _ = CompositeFormat.Parse(text);
        return text;
    }

    private static string[] GetFormatArguments(string text) =>
        Regex.Matches(text, @"\{\{|\{([0-9]+)")
            .Where(match => match.Groups[1].Success)
            .Select(match => match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToArray();
}
