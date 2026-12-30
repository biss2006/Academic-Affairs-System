using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Statistics.Application.Queries;

internal sealed class PassRateStatisticsQuery(Guid? academicTermId, Guid? collegeId, Guid? courseId)
    : StatisticsQuery("pass-rates", collegeId, "Exports.Statistics.PassRates")
{
    protected override string[] Filters => [KeyPart(academicTermId), KeyPart(courseId)];

    internal override async Task<StatisticsReport> LoadAsync(
        AppDbContext db, Guid? effectiveCollegeId, CancellationToken cancellationToken)
    {
        var recordsQuery = db.GradeRecords.AsNoTracking()
            .Where(r => r.PublishedAt != null ||
                        r.GradeSheet!.Status == GradeSheetStatus.Published)
            .Where(r => academicTermId == null || r.GradeSheet!.TeachingTask!.AcademicTermId == academicTermId)
            .Where(r => effectiveCollegeId == null || r.Student!.AdministrativeClass!.Major!.CollegeId == effectiveCollegeId)
            .Where(r => courseId == null || r.GradeSheet!.TeachingTask!.CourseId == courseId);

        var byCollege = await recordsQuery
            .GroupBy(r => new { r.Student!.AdministrativeClass!.Major!.CollegeId, CollegeName = r.Student.AdministrativeClass.Major.College!.Name })
            .Select(g => new
            {
                collegeName = g.Key.CollegeName,
                total = g.Count(),
                passed = g.Count(r => r.IsPassed == true || r.IsPassed == null && r.TotalScore != null && r.TotalScore >= 60),
            })
            .ToListAsync(cancellationToken);

        var byCollegeResult = byCollege.Select(x => new
        {
            x.collegeName,
            x.total,
            passRate = x.total > 0 ? Math.Round((double)x.passed / x.total, 4) : 0
        }).OrderByDescending(x => x.passRate).ToList();

        var byCourse = await recordsQuery
            .GroupBy(r => new { r.GradeSheet!.TeachingTask!.CourseId, CourseCode = r.GradeSheet.TeachingTask.Course!.Code, CourseName = r.GradeSheet.TeachingTask.Course!.Name })
            .Select(g => new
            {
                courseCode = g.Key.CourseCode,
                courseName = g.Key.CourseName,
                total = g.Count(),
                passed = g.Count(r => r.IsPassed == true || r.IsPassed == null && r.TotalScore != null && r.TotalScore >= 60),
            })
            .ToListAsync(cancellationToken);

        var byCourseResult = byCourse.Select(x => new
        {
            x.courseCode,
            x.courseName,
            x.total,
            passRate = x.total > 0 ? Math.Round((double)x.passed / x.total, 4) : 0
        }).OrderByDescending(x => x.passRate).ToList();

        var topFail = byCourseResult.Where(x => x.total >= 10).OrderBy(x => x.passRate).Take(10).ToList();

        // trend by term
        var termRecords = await db.GradeRecords.AsNoTracking()
            .Where(r => r.PublishedAt != null ||
                        r.GradeSheet!.Status == GradeSheetStatus.Published)
            .Where(r => effectiveCollegeId == null || r.Student!.AdministrativeClass!.Major!.CollegeId == effectiveCollegeId)
            .Where(r => courseId == null || r.GradeSheet!.TeachingTask!.CourseId == courseId)
            .Select(r => new { r.TotalScore, r.IsPassed, TermName = r.GradeSheet!.TeachingTask!.AcademicTerm!.Name })
            .ToListAsync(cancellationToken);

        var trendByTerm = termRecords
            .GroupBy(x => x.TermName)
            .Select(g => new
            {
                termName = g.Key,
                passRate = Math.Round((double)g.Count(x => x.IsPassed == true || x.IsPassed == null && x.TotalScore != null && x.TotalScore >= 60) /
                    Math.Max(1, g.Count(x => x.TotalScore != null)), 4)
            })
            .OrderBy(x => x.termName)
            .ToList();

        // by course nature
        var byNature = await recordsQuery
            .GroupBy(r => r.GradeSheet!.TeachingTask!.Course!.Nature)
            .Select(g => new
            {
                nature = g.Key.ToString(),
                total = g.Count(),
                passed = g.Count(r => r.IsPassed == true || r.IsPassed == null && r.TotalScore != null && r.TotalScore >= 60),
            })
            .ToListAsync(cancellationToken);

        var byNatureResult = byNature.Select(x => new
        {
            natureLabel = MapCourseNature(x.nature),
            x.total,
            passRate = x.total > 0 ? Math.Round((double)x.passed / x.total, 4) : 0
        }).ToList();

        var totalRecords = await recordsQuery.CountAsync(cancellationToken);
        var totalPassed = await recordsQuery.CountAsync(r => r.IsPassed == true || r.IsPassed == null && r.TotalScore != null && r.TotalScore >= 60, cancellationToken);

        var data = new
        {
            overallPassRate = totalRecords > 0 ? Math.Round((double)totalPassed / totalRecords, 4) : 0,
            totalRecords,
            byCollege = byCollegeResult,
            byCourse = byCourseResult,
            byCourseTopFail = topFail,
            trendByTerm,
            passRateByNature = byNatureResult,
        };

        return new StatisticsReport(data, () => new()
        {
            { SharedResourceText.Get("Exports.Statistics.PassRateByCollege"), data.byCollege.Select(x => new object?[] { x.collegeName, x.passRate, x.total }) },
            { SharedResourceText.Get("Exports.Statistics.PassRateByCourse"), data.byCourse.Select(x => new object?[] { x.courseCode, x.courseName, x.passRate, x.total }) },
            { SharedResourceText.Get("Exports.Statistics.TermTrend"), data.trendByTerm.Select(x => new object?[] { x.termName, x.passRate }) },
            { SharedResourceText.Get("Exports.Statistics.CourseNature"), data.passRateByNature.Select(x => new object?[] { x.natureLabel, x.passRate, x.total }) },
        });
    }

    private static string MapCourseNature(string nature) => nature switch
    {
        "GeneralRequired" => SharedResourceText.Get("Exports.Values.CourseType.GeneralRequired"),
        "MajorRequired" => SharedResourceText.Get("Exports.Values.CourseType.MajorRequired"),
        "MajorElective" => SharedResourceText.Get("Exports.Values.CourseType.MajorElective"),
        "GeneralElective" => SharedResourceText.Get("Exports.Values.CourseType.GeneralElective"),
        "Practice" => SharedResourceText.Get("Statistics.Labels.Practice"),
        _ => nature
    };
}
