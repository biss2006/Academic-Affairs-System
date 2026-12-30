using System.Globalization;
using Jiaowu.Api.Modules.Grades.Application.Queries;
using Jiaowu.Api.Modules.Grades.Contracts;

namespace Jiaowu.Api.Tests;

public sealed class GradeAnalyticsLocalizationTests
{
    [Fact]
    public void Benchmarks_UseRequestLanguageWithoutChangingCachedReport()
    {
        var originalCulture = CultureInfo.CurrentUICulture;
        var original = new TeachingClassAnalysisReport(
            false, Guid.NewGuid(), Guid.NewGuid(), "TASK", "Class", "C", "Course", "Term", null, [],
            [new("GradeAnalytics.Benchmarks.University", "GradeAnalytics.Benchmarks.UniversityCourse", 10, 100, 80, 60, 90),
                new("GradeAnalytics.Benchmarks.Major", "计算机", 5, 90, 80, 70, 100)], [], null);
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            var english = TeachingClassReportQuery.LocalizeBenchmarks(original);
            Assert.Equal("University", english.ScopeBenchmarks[0].Scope);
            Assert.Equal("University course", english.ScopeBenchmarks[0].Name);
            Assert.Equal("Major", english.ScopeBenchmarks[1].Scope);
            Assert.Equal("计算机", english.ScopeBenchmarks[1].Name);
            Assert.Equal("GradeAnalytics.Benchmarks.University", original.ScopeBenchmarks[0].Scope);

            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("zh-CN");
            var chinese = TeachingClassReportQuery.LocalizeBenchmarks(original);
            Assert.Equal("全校", chinese.ScopeBenchmarks[0].Scope);
            Assert.Equal("全校同课程", chinese.ScopeBenchmarks[0].Name);
        }
        finally { CultureInfo.CurrentUICulture = originalCulture; }
    }
}
