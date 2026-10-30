using Jiaowu.Api.Infrastructure.Localization;
using System.Globalization;
using System.Resources;

namespace Jiaowu.Api.Tests;

public sealed class AppCulturesTests
{
    [Theory]
    [InlineData(null, "zh-CN")]
    [InlineData("zh", "zh-CN")]
    [InlineData("zh-Hans-CN", "zh-CN")]
    [InlineData("en", "en-US")]
    [InlineData("en-GB", "en-US")]
    [InlineData("fr-FR", "zh-CN")]
    public void Normalize_MapsSupportedLanguageFamilies(string? value, string expected)
    {
        Assert.Equal(expected, AppCultures.Normalize(value));
    }

    [Fact]
    public void SharedResource_ContainsEnglishServerErrors()
    {
        var resources = new ResourceManager(
            "Jiaowu.Api.Resources.Infrastructure.Localization.SharedResource",
            typeof(SharedResource).Assembly);

        var title = resources.GetString(
            "Errors.Unhandled.Title",
            CultureInfo.GetCultureInfo(AppCultures.English));

        Assert.Equal("The server encountered an error", title);
    }

    [Fact]
    public void SharedResource_ContainsEnglishDashboardMessages()
    {
        var resources = new ResourceManager(
            "Jiaowu.Api.Resources.Infrastructure.Localization.SharedResource",
            typeof(SharedResource).Assembly);

        var message = resources.GetString(
            "Dashboard.Teacher.Subtitle.Active",
            CultureInfo.GetCultureInfo(AppCultures.English));

        Assert.Equal("You are teaching {0} classes this term, with an estimated {1} hours.", message);
    }
}
