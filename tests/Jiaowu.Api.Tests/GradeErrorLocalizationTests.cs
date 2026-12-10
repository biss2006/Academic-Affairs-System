using System.Globalization;
using System.Reflection;
using Jiaowu.Api.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Tests;

public sealed class GradeErrorLocalizationTests
{
    [Fact]
    public void GradeErrorsFollowRequestCultureAndPreserveUnknownDetails()
    {
        var method = typeof(GradesController).GetMethod("LocalizeGradeError", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var controller = new GradesController(null!, null!);
        const string original = "成绩必须在 0—100 分之间。";
        var culture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            Assert.Equal("Grades must be between 0 and 100.", method.Invoke(controller, [original]));
            Assert.Equal("custom detail", method.Invoke(controller, ["custom detail"]));
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
            Assert.Equal(original, method.Invoke(controller, [original]));
        }
        finally { CultureInfo.CurrentUICulture = culture; }
    }

    [Fact]
    public void ParameterizedMessagesPreserveNamesAndFollowCulture()
    {
        var method = typeof(GradesController).GetMethod("GradeMessage", BindingFlags.NonPublic | BindingFlags.Static)!;
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            Assert.Equal("Row 12: 张三 is missing a grade.", method.Invoke(null, ["第 12 行：张三缺少成绩。", "Row 12: 张三 is missing a grade."]));
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
            Assert.Equal("第 12 行：张三缺少成绩。", method.Invoke(null, ["第 12 行：张三缺少成绩。", "Row 12: 张三 is missing a grade."]));
        }
        finally { CultureInfo.CurrentUICulture = original; }
    }

    [Fact]
    public void ConflictResponseKeepsStatusAndLocalizesProblemDetails()
    {
        var controller = new GradesController(null!, null!);
        var method = typeof(GradesController).GetMethod("ConflictProblem", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var original = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            var response = Assert.IsType<ConflictObjectResult>(method.Invoke(controller, ["该教学班已经建立成绩单。", null]));
            var details = Assert.IsType<ProblemDetails>(response.Value);
            Assert.Equal(409, response.StatusCode);
            Assert.Equal(409, details.Status);
            Assert.Equal("A grade sheet already exists for this teaching class.", details.Detail);
        }
        finally { CultureInfo.CurrentUICulture = original; }
    }
}
