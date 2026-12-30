using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Statistics.Application.Queries;

internal sealed class CourseStatisticsQuery(Guid? collegeId, Guid? categoryId, CourseNature? nature)
    : StatisticsQuery("courses", collegeId, "Exports.Statistics.Courses")
{
    protected override string[] Filters => [KeyPart(categoryId), KeyPart(nature)];

    internal override async Task<StatisticsReport> LoadAsync(
        AppDbContext db, Guid? effectiveCollegeId, CancellationToken cancellationToken)
    {
        var baseQuery = db.Courses.AsNoTracking()
            .Where(c => effectiveCollegeId == null || c.CollegeId == effectiveCollegeId)
            .Where(c => categoryId == null || c.CourseCategoryId == categoryId)
            .Where(c => nature == null || c.Nature == nature);

        var byCollege = await baseQuery
            .GroupBy(c => new { c.CollegeId, CollegeName = c.College!.Name })
            .Select(g => new { collegeId = g.Key.CollegeId, collegeName = g.Key.CollegeName, count = g.Count() })
            .OrderByDescending(x => x.count)
            .ToListAsync(cancellationToken);

        var byCategory = await baseQuery
            .GroupBy(c => new { c.CourseCategoryId, CategoryName = c.CourseCategory!.Name })
            .Select(g => new { categoryId = g.Key.CourseCategoryId, categoryName = g.Key.CategoryName, count = g.Count() })
            .OrderByDescending(x => x.count)
            .ToListAsync(cancellationToken);

        var byNature = await baseQuery
            .GroupBy(c => c.Nature)
            .Select(g => new { nature = g.Key.ToString(), natureLabel = MapCourseNature(g.Key), count = g.Count() })
            .ToListAsync(cancellationToken);

        var byAssessment = await baseQuery
            .GroupBy(c => c.AssessmentMethod)
            .Select(g => new { method = g.Key.ToString(), label = g.Key == AssessmentMethod.Examination ? SharedResourceText.Get("Exports.Values.Assessment.Examination") : SharedResourceText.Get("Exports.Values.Assessment.Coursework"), count = g.Count() })
            .ToListAsync(cancellationToken);

        // credit distribution in-memory
        var credits = await baseQuery.Select(c => c.Credits).ToListAsync(cancellationToken);
        var creditDistribution = new[]
        {
            new { range = "0-1", min = 0m, max = 1m, count = credits.Count(c => c > 0 && c <= 1) },
            new { range = "1-2", min = 1m, max = 2m, count = credits.Count(c => c > 1 && c <= 2) },
            new { range = "2-3", min = 2m, max = 3m, count = credits.Count(c => c > 2 && c <= 3) },
            new { range = "3-4", min = 3m, max = 4m, count = credits.Count(c => c > 3 && c <= 4) },
            new { range = "4-5", min = 4m, max = 5m, count = credits.Count(c => c > 4 && c <= 5) },
            new { range = "5+", min = 5m, max = 99m, count = credits.Count(c => c > 5) },
        };

        var totalCourses = await baseQuery.CountAsync(cancellationToken);

        var data = new { byCollege, byCategory, byNature, creditDistribution, byAssessment, totals = new { totalCourses } };

        return new StatisticsReport(data, () => new()
        {
            { SharedResourceText.Get("Exports.Statistics.CoursesByCollege"), data.byCollege.Select(x => new object?[] { x.collegeName, x.count }) },
            { SharedResourceText.Get("Exports.Statistics.CoursesByCategory"), data.byCategory.Select(x => new object?[] { x.categoryName, x.count }) },
            { SharedResourceText.Get("Exports.Statistics.CourseNature"), data.byNature.Select(x => new object?[] { x.natureLabel, x.count }) },
            { SharedResourceText.Get("Exports.Statistics.Credits"), data.creditDistribution.Select(x => new object?[] { x.range, x.count }) },
            { SharedResourceText.Get("Exports.Statistics.Assessment"), data.byAssessment.Select(x => new object?[] { x.label, x.count }) },
        });
    }

    private static string MapCourseNature(CourseNature nature) => nature switch
    {
        CourseNature.GeneralRequired => SharedResourceText.Get("Exports.Values.CourseType.GeneralRequired"),
        CourseNature.MajorRequired => SharedResourceText.Get("Exports.Values.CourseType.MajorRequired"),
        CourseNature.MajorElective => SharedResourceText.Get("Exports.Values.CourseType.MajorElective"),
        CourseNature.GeneralElective => SharedResourceText.Get("Exports.Values.CourseType.GeneralElective"),
        CourseNature.Practice => SharedResourceText.Get("Statistics.Labels.Practice"),
        _ => nature.ToString()
    };
}
