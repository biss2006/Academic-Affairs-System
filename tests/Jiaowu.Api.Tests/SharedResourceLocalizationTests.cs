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
        var chinese = Resources.GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
        var english = Resources.GetResourceSet(CultureInfo.GetCultureInfo(AppCultures.English), true, false)!;
        var chineseKeys = GetKeys(chinese);
        var englishKeys = GetKeys(english);

        Assert.Equal(chineseKeys, englishKeys);
        foreach (var key in chineseKeys)
        {
            Assert.Matches(@"\A[A-Z][A-Za-z0-9]*(\.[A-Z][A-Za-z0-9]*)+\z", key);
            var chineseText = GetMessage(chinese, key);
            var englishText = GetMessage(english, key);
            Assert.Equal(GetFormatArguments(chineseText), GetFormatArguments(englishText));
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
