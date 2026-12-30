using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Statistics.Application.Queries;

internal sealed class StudentStatisticsQuery(Guid? collegeId, Guid? majorId, Guid? classId, int? grade, int? enrollmentYear)
    : StatisticsQuery("students", collegeId, "Exports.Statistics.Students")
{
    protected override string[] Filters => [KeyPart(majorId), KeyPart(classId), KeyPart(grade), KeyPart(enrollmentYear)];

    internal override async Task<StatisticsReport> LoadAsync(
        AppDbContext db, Guid? effectiveCollegeId, CancellationToken cancellationToken)
    {
        var baseQuery = db.Students.AsNoTracking()
            .Where(s => effectiveCollegeId == null ||
                s.AdministrativeClass!.Major!.CollegeId == effectiveCollegeId)
            .Where(s => majorId == null || s.AdministrativeClass!.MajorId == majorId)
            .Where(s => classId == null || s.AdministrativeClassId == classId)
            .Where(s => grade == null || s.AdministrativeClass!.Grade == grade)
            .Where(s => enrollmentYear == null || s.EnrollmentYear == enrollmentYear);

        var byCollege = await baseQuery
            .GroupBy(s => new { s.AdministrativeClass!.Major!.CollegeId, CollegeName = s.AdministrativeClass.Major.College!.Name })
            .Select(g => new { collegeId = g.Key.CollegeId, collegeName = g.Key.CollegeName, count = g.Count() })
            .OrderByDescending(x => x.count)
            .ToListAsync(cancellationToken);

        var byMajor = await baseQuery
            .GroupBy(s => new { s.AdministrativeClass!.MajorId, MajorName = s.AdministrativeClass.Major!.Name, CollegeName = s.AdministrativeClass.Major.College!.Name })
            .Select(g => new { majorId = g.Key.MajorId, majorName = g.Key.MajorName, collegeName = g.Key.CollegeName, count = g.Count() })
            .OrderByDescending(x => x.count)
            .ToListAsync(cancellationToken);

        var byClass = await baseQuery
            .GroupBy(s => new { s.AdministrativeClassId, ClassName = s.AdministrativeClass!.Name, s.AdministrativeClass.Grade, MajorName = s.AdministrativeClass.Major!.Name })
            .Select(g => new { classId = g.Key.AdministrativeClassId, className = g.Key.ClassName, grade = g.Key.Grade, majorName = g.Key.MajorName, count = g.Count() })
            .OrderByDescending(x => x.count)
            .ToListAsync(cancellationToken);

        var byGrade = await baseQuery
            .GroupBy(s => s.AdministrativeClass!.Grade)
            .Select(g => new { grade = g.Key, count = g.Count() })
            .OrderBy(x => x.grade)
            .ToListAsync(cancellationToken);

        var byStatus = await baseQuery
            .GroupBy(s => s.Status)
            .Select(g => new { status = g.Key.ToString(), count = g.Count() })
            .ToListAsync(cancellationToken);

        var byGender = await baseQuery
            .GroupBy(s => s.Gender)
            .Select(g => new { gender = g.Key.ToString(), count = g.Count() })
            .ToListAsync(cancellationToken);

        var enrollmentTrend = await db.Students.AsNoTracking()
            .Where(s => effectiveCollegeId == null || s.AdministrativeClass!.Major!.CollegeId == effectiveCollegeId)
            .GroupBy(s => s.EnrollmentYear)
            .Select(g => new { year = g.Key, count = g.Count() })
            .OrderBy(x => x.year)
            .ToListAsync(cancellationToken);

        var totalStudents = await baseQuery.CountAsync(cancellationToken);

        var data = new
        {
            byCollege,
            byMajor,
            byClass,
            byGrade,
            byStatus,
            byGender,
            enrollmentTrend,
            totals = new { totalStudents }
        };

        return new StatisticsReport(data, () => new()
        {
            { SharedResourceText.Get("Exports.Statistics.StudentCountByCollege"), data.byCollege.Select(x => new object?[] { x.collegeName, x.count }) },
            { SharedResourceText.Get("Exports.Statistics.StudentCountByMajor"), data.byMajor.Select(x => new object?[] { x.majorName, x.collegeName, x.count }) },
            { SharedResourceText.Get("Exports.Statistics.StudentCountByClass"), data.byClass.Select(x => new object?[] { x.className, x.grade, x.majorName, x.count }) },
            { SharedResourceText.Get("Exports.Statistics.EnrollmentTrends"), data.enrollmentTrend.Select(x => new object?[] { x.year, x.count }) },
            { SharedResourceText.Get("Exports.Statistics.GenderDistribution"), data.byGender.Select(x => new object?[] { x.gender, x.count }) },
            { SharedResourceText.Get("Exports.Statistics.StudentStatus"), data.byStatus.Select(x => new object?[] { x.status, x.count }) },
        });
    }
}
