using System.Globalization;
using System.Reflection;
using Jiaowu.Api.Controllers;

namespace Jiaowu.Api.Tests;

public sealed class GradeErrorLocalizationTests
{
    [Fact]
    public void GradeErrorsFollowRequestCultureAndPreserveUnknownDetails()
    {
        var method = typeof(GradesController).GetMethod("LocalizeGradeError", BindingFlags.NonPublic | BindingFlags.Static)!;
        const string original = "成绩必须在 0—100 分之间。";
        var culture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            Assert.Equal("Grades must be between 0 and 100.", method.Invoke(null, [original]));
            Assert.Equal("custom detail", method.Invoke(null, ["custom detail"]));
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
            Assert.Equal(original, method.Invoke(null, [original]));
        }
        finally { CultureInfo.CurrentUICulture = culture; }
    }
}
