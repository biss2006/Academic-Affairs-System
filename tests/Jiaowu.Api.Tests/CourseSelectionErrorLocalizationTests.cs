using System.Globalization;
using System.Reflection;
using Jiaowu.Api.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Tests;

public sealed class CourseSelectionErrorLocalizationTests
{
    [Fact]
    public void ConflictResponseUsesRequestCultureAndPreservesStatus()
    {
        var controller = new CourseSelectionsController(null!, null!);
        var method = typeof(CourseSelectionsController).GetMethod("ConflictProblem", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            var english = Assert.IsType<ConflictObjectResult>(method.Invoke(controller, ["该教学班名额已满。"]));
            Assert.Equal(409, english.StatusCode);
            Assert.Equal("This teaching class is full.", Assert.IsType<ProblemDetails>(english.Value).Detail);
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
            var chinese = Assert.IsType<ConflictObjectResult>(method.Invoke(controller, ["该教学班名额已满。"]));
            Assert.Equal("该教学班名额已满。", Assert.IsType<ProblemDetails>(chinese.Value).Detail);
        }
        finally { CultureInfo.CurrentUICulture = original; }
    }

    [Fact]
    public void UnknownDetailsArePreserved()
    {
        var method = typeof(CourseSelectionsController).GetMethod("LocalizeSelectionError", BindingFlags.NonPublic | BindingFlags.Static)!;
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            Assert.Equal("custom detail", method.Invoke(null, ["custom detail"]));
        }
        finally { CultureInfo.CurrentUICulture = original; }
    }

    [Fact]
    public void DynamicEligibilityMessageUsesTheRequestLanguage()
    {
        var method = typeof(CourseSelectionsController).GetMethod("SelectionMessage", BindingFlags.NonPublic | BindingFlags.Static)!;
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            Assert.Equal("You have reached the limit of 3 courses.", method.Invoke(null, ["你已达到最多 3 门课程限制。", "You have reached the limit of 3 courses."]));
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
            Assert.Equal("你已达到最多 3 门课程限制。", method.Invoke(null, ["你已达到最多 3 门课程限制。", "You have reached the limit of 3 courses."]));
        }
        finally { CultureInfo.CurrentUICulture = original; }
    }
}
