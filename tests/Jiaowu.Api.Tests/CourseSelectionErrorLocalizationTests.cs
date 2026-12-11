using System.Globalization;
using System.Reflection;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Infrastructure.Localization;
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
            var english = Assert.IsType<ConflictObjectResult>(method.Invoke(controller, [SharedResourceText.Get("CourseSelection.Errors.ThisTeachingClassIsFull")]));
            Assert.Equal(409, english.StatusCode);
            Assert.Equal("This teaching class is full.", Assert.IsType<ProblemDetails>(english.Value).Detail);
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
            var chinese = Assert.IsType<ConflictObjectResult>(method.Invoke(controller, [SharedResourceText.Get("CourseSelection.Errors.ThisTeachingClassIsFull")]));
            Assert.Equal("该教学班名额已满。", Assert.IsType<ProblemDetails>(chinese.Value).Detail);
        }
        finally { CultureInfo.CurrentUICulture = original; }
    }

    [Fact]
    public void UnknownDetailsArePreserved()
    {
        var controller = new CourseSelectionsController(null!, null!);
        var method = typeof(CourseSelectionsController).GetMethod("ConflictProblem", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            var response = Assert.IsType<ConflictObjectResult>(method.Invoke(controller, ["custom detail"]));
            Assert.Equal("custom detail", Assert.IsType<ProblemDetails>(response.Value).Detail);
        }
        finally { CultureInfo.CurrentUICulture = original; }
    }

    [Fact]
    public void DynamicEligibilityMessageUsesTheRequestLanguage()
    {
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            Assert.Equal("You have reached the limit of 3 courses for this round.", SharedResourceText.Get("CourseSelection.Messages.CourseLimit", 3));
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
            Assert.Equal("你已达到本轮最多 3 门课程限制。", SharedResourceText.Get("CourseSelection.Messages.CourseLimit", 3));
        }
        finally { CultureInfo.CurrentUICulture = original; }
    }
}
