using Microsoft.Extensions.DependencyInjection;
using System.Globalization;
using System.Resources;
using System.Text;
using System.Text.RegularExpressions;
using Jiaowu.Api.Infrastructure.Localization;

namespace Jiaowu.Api.Tests;

public sealed class SharedResourceLocalizationTests
{
    [Fact]
    public void CatalogsHaveMatchingSemanticKeysAndFormatArguments()
    {
        Assert.NotEmpty(ModuleResourceCatalog.Managers);
        var allKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var manager in ModuleResourceCatalog.Managers)
        {
            var reference = manager.GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
            Assert.NotNull(reference);
            var keys = GetKeys(reference);
            Assert.NotEmpty(keys);
            var formats = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (var key in keys)
            {
                Assert.True(allKeys.Add(key), $"Duplicate key {key} in {manager.BaseName}.");
                Assert.Matches(@"\A[A-Z][A-Za-z0-9]*(\.[A-Z][A-Za-z0-9]*)+\z", key);
                formats.Add(key, GetFormatArguments(GetMessage(reference, key)));
            }
            foreach (var culture in AppCultures.Supported.Where(culture => culture.Name != AppCultures.Default))
            {
                var translated = manager.GetResourceSet(culture, true, false);
                Assert.NotNull(translated);
                Assert.Equal(keys, GetKeys(translated));
                foreach (var key in keys)
                {
                    var expected = GetMessage(translated, key);
                    Assert.Equal(formats[key], GetFormatArguments(expected));
                    Assert.Equal(expected, ModuleResourceCatalog.GetString(key, culture));
                }
            }
        }
    }

    [Fact]
    public void DependencyInjectionLocalizerLoadsModulesAndPreservesCultureFallback()
    {
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        services.AddLogging();
        services.AddLocalization(options => options.ResourcesPath = "Resources");
        services.AddSingleton<Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>, ModuleStringLocalizer>();
        using var provider = services.BuildServiceProvider();
        var localizer = provider.GetRequiredService<Microsoft.Extensions.Localization.IStringLocalizer<SharedResource>>();
        var original = CultureInfo.CurrentUICulture;
        try
        {
            foreach (var culture in AppCultures.Supported)
            {
                CultureInfo.CurrentUICulture = culture;
                foreach (var manager in ModuleResourceCatalog.Managers)
                {
                    var reference = manager.GetResourceSet(CultureInfo.InvariantCulture, true, false)!;
                    foreach (var key in GetKeys(reference))
                    {
                        Assert.False(localizer[key].ResourceNotFound);
                        Assert.Equal(manager.GetString(key, culture), localizer[key].Value);
                    }
                }
                Assert.Equal(ModuleResourceCatalog.GetStrings(culture, true).Count(),
                    localizer.GetAllStrings(true).Count());
            }
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-GB");
            Assert.Equal(SharedResourceText.GetDefault("GraduationTheses.Messages.CollegeTermRequired"),
                localizer["GraduationTheses.Messages.CollegeTermRequired"].Value);
            Assert.True(localizer["Unknown.Resource"].ResourceNotFound);
            Assert.Equal("Unknown.Resource", localizer["Unknown.Resource"].Value);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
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
