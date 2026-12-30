using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Statistics.Application.Queries;

internal sealed class GradeStatisticsQuery(Guid? academicTermId, Guid? collegeId, Guid? majorId, Guid? classId, Guid? courseId)
    : StatisticsQuery("grades", collegeId, "Exports.Statistics.Grades")
{
    protected override string[] Filters => [KeyPart(academicTermId), KeyPart(majorId), KeyPart(classId), KeyPart(courseId)];

    internal override async Task<StatisticsReport> LoadAsync(
        AppDbContext db, Guid? effectiveCollegeId, CancellationToken cancellationToken)
    {
        var recordsQuery = db.GradeRecords.AsNoTracking()
            .Where(r => r.PublishedAt != null ||
                        r.GradeSheet!.Status == GradeSheetStatus.Published)
            .Where(r => academicTermId == null || r.GradeSheet!.TeachingTask!.AcademicTermId == academicTermId)
            .Where(r => effectiveCollegeId == null || r.Student!.AdministrativeClass!.Major!.CollegeId == effectiveCollegeId)
            .Where(r => majorId == null || r.Student!.AdministrativeClass!.MajorId == majorId)
            .Where(r => classId == null || r.Student!.AdministrativeClassId == classId)
            .Where(r => courseId == null || r.GradeSheet!.TeachingTask!.CourseId == courseId);

        // fetch scores in-memory for distribution bucketing
        var scores = await recordsQuery
            .Where(r => r.TotalScore != null)
            .Select(r => r.TotalScore!.Value)
            .ToListAsync(cancellationToken);

        var scoreDistribution = new[]
        {
            new { range = "0-59", label = SharedResourceText.Get("Exports.Values.Fail"), count = scores.Count(s => s < 60) },
            new { range = "60-69", label = SharedResourceText.Get("Statistics.Labels.Pass"), count = scores.Count(s => s >= 60 && s < 70) },
            new { range = "70-79", label = SharedResourceText.Get("Statistics.Labels.Fair"), count = scores.Count(s => s >= 70 && s < 80) },
            new { range = "80-89", label = SharedResourceText.Get("Exports.Values.Good"), count = scores.Count(s => s >= 80 && s < 90) },
            new { range = "90-100", label = SharedResourceText.Get("Exports.Values.Excellent"), count = scores.Count(s => s >= 90) },
        };

        var gpas = await recordsQuery
            .Where(r => r.GradePoint != null)
            .Select(r => r.GradePoint!.Value)
            .ToListAsync(cancellationToken);

        var gpaDistribution = new[]
        {
            new { range = "0-0.9", count = gpas.Count(g => g < 1.0m) },
            new { range = "1.0-1.9", count = gpas.Count(g => g >= 1.0m && g < 2.0m) },
            new { range = "2.0-2.9", count = gpas.Count(g => g >= 2.0m && g < 3.0m) },
            new { range = "3.0-3.5", count = gpas.Count(g => g >= 3.0m && g < 3.6m) },
            new { range = "3.6-4.0", count = gpas.Count(g => g >= 3.6m) },
        };

        var passRateByCollege = await db.GradeRecords.AsNoTracking()
            .Where(r => r.PublishedAt != null ||
                        r.GradeSheet!.Status == GradeSheetStatus.Published)
            .Where(r => academicTermId == null || r.GradeSheet!.TeachingTask!.AcademicTermId == academicTermId)
            .Where(r => effectiveCollegeId == null || r.Student!.AdministrativeClass!.Major!.CollegeId == effectiveCollegeId)
            .GroupBy(r => new { r.Student!.AdministrativeClass!.Major!.CollegeId, CollegeName = r.Student.AdministrativeClass.Major.College!.Name })
            .Select(g => new
            {
                collegeName = g.Key.CollegeName,
                totalRecords = g.Count(),
                passedRecords = g.Count(r => r.IsPassed == true || r.IsPassed == null && r.TotalScore != null && r.TotalScore >= 60),
                averageScore = g.Where(r => r.TotalScore != null).Average(r => (double?)r.TotalScore) ?? 0,
            })
            .OrderByDescending(x => x.totalRecords)
            .ToListAsync(cancellationToken);

        var passRateByCollegeResult = passRateByCollege.Select(x => new
        {
            x.collegeName,
            x.totalRecords,
            passRate = x.totalRecords > 0 ? Math.Round((double)x.passedRecords / x.totalRecords, 4) : 0,
            averageScore = Math.Round(x.averageScore, 1)
        }).ToList();

        var averageByCourse = await db.GradeRecords.AsNoTracking()
            .Where(r => r.PublishedAt != null ||
                        r.GradeSheet!.Status == GradeSheetStatus.Published)
            .Where(r => academicTermId == null || r.GradeSheet!.TeachingTask!.AcademicTermId == academicTermId)
            .Where(r => effectiveCollegeId == null || r.GradeSheet!.TeachingTask!.Course!.CollegeId == effectiveCollegeId)
            .GroupBy(r => new { r.GradeSheet!.TeachingTask!.CourseId, CourseName = r.GradeSheet.TeachingTask.Course!.Name })
            .Select(g => new
            {
                courseName = g.Key.CourseName,
                recordCount = g.Count(),
                averageScore = g.Where(r => r.TotalScore != null).Average(r => (double?)r.TotalScore) ?? 0,
            })
            .OrderByDescending(x => x.recordCount)
            .Take(20)
            .ToListAsync(cancellationToken);

        var hasScores = scores.Count > 0;
        var data = new
        {
            scoreDistribution,
            gpaDistribution,
            passRateByCollege = passRateByCollegeResult,
            averageByCourse = averageByCourse.Select(x => new { x.courseName, x.recordCount, averageScore = Math.Round(x.averageScore, 1) }),
            overall = new
            {
                averageScore = hasScores ? Math.Round(scores.Average(), 1) : 0,
                passRate = hasScores ? Math.Round((double)scores.Count(s => s >= 60) / scores.Count, 4) : 0,
                totalRecords = scores.Count
            }
        };

        return new StatisticsReport(data, () => new()
        {
            { SharedResourceText.Get("Exports.Statistics.GradeDistribution"), data.scoreDistribution.Select(x => new object?[] { x.label, x.count }) },
            { SharedResourceText.Get("Exports.Statistics.GpaDistribution"), data.gpaDistribution.Select(x => new object?[] { x.range, x.count }) },
            { SharedResourceText.Get("Exports.Statistics.PassRateByCollege"), data.passRateByCollege.Select(x => new object?[] { x.collegeName, x.passRate, x.averageScore, x.totalRecords }) },
            { SharedResourceText.Get("Exports.Statistics.TopCourseAverages"), data.averageByCourse.Select(x => new object?[] { x.courseName, x.averageScore, x.recordCount }) },
            { SharedResourceText.Get("Exports.Statistics.Overall"), new List<object?[]> { new object?[] { data.overall.averageScore, data.overall.passRate, data.overall.totalRecords } } },
        });
    }
}
