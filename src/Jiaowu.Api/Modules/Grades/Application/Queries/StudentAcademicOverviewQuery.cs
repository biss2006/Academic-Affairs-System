using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Grades.Application.Queries;

internal sealed class StudentAcademicOverviewQuery(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IAppCache cache)
{
    public async Task<StudentAcademicOverviewResponse?> ExecuteAsync(CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var student = await db.Students.AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new StudentAcademicScope(
                x.Id,
                x.AdministrativeClassId,
                x.AdministrativeClass!.MajorId,
                x.AdministrativeClass.Major!.CollegeId))
            .FirstOrDefaultAsync(cancellationToken);
        if (student is null)
            return null;

        return await cache.GetOrCreateAsync(
            AppCacheKeys.StudentAcademicOverview(student.Id),
            token => BuildStudentAcademicOverviewAsync(student, token),
            AppCacheProfile.Analytics,
            [AppCacheTags.StudentAcademicStatistics],
            cancellationToken);
    }

    private async Task<StudentAcademicOverviewResponse> BuildStudentAcademicOverviewAsync(
        StudentAcademicScope student,
        CancellationToken cancellationToken)
    {
        var summary = await db.StudentAcademicStatistics.AsNoTracking()
            .FirstOrDefaultAsync(x => x.StudentId == student.Id, cancellationToken);
        var students = await db.StudentAcademicStatistics.AsNoTracking()
            .Select(x => new StudentAcademicAggregate(
                x.StudentId,
                x.Student!.AdministrativeClassId,
                x.Student.AdministrativeClass!.MajorId,
                x.Student.AdministrativeClass.Major!.CollegeId,
                x.CourseCount,
                x.Gpa,
                x.WeightedAverageScore,
                x.AverageScore))
            .ToListAsync(cancellationToken);
        var current = summary is null
            ? StudentAcademicAggregate.Empty(
                student.Id,
                student.AdministrativeClassId,
                student.MajorId,
                student.CollegeId)
            : new StudentAcademicAggregate(
                student.Id,
                student.AdministrativeClassId,
                student.MajorId,
                student.CollegeId,
                summary.CourseCount,
                summary.Gpa,
                summary.WeightedAverageScore,
                summary.AverageScore);
        var termTrend = await db.StudentAcademicTermStatistics.AsNoTracking()
            .Where(x => x.StudentId == student.Id)
            .OrderBy(x => x.AcademicTerm!.StartDate)
            .Select(x => new StudentTermAcademicTrend(
                x.AcademicTermId,
                x.AcademicTerm!.Name,
                x.CourseCount,
                x.Gpa,
                x.WeightedAverageScore,
                x.AverageScore))
            .ToListAsync(cancellationToken);

        return new StudentAcademicOverviewResponse(
            summary is null,
            current.CourseCount,
            summary?.CalculatedAt,
            termTrend,
            new StudentAcademicMetrics(
                AcademicMetric.Create(current.Gpa, students, x => x.Gpa, current),
                AcademicMetric.Create(
                    current.WeightedAverageScore,
                    students,
                    x => x.WeightedAverageScore,
                    current),
                AcademicMetric.Create(
                    current.AverageScore,
                    students,
                    x => x.AverageScore,
                    current)));
    }
}

internal sealed record StudentAcademicScope(
    Guid Id,
    Guid AdministrativeClassId,
    Guid MajorId,
    Guid CollegeId);

internal sealed record StudentAcademicOverviewResponse(
    bool IsRefreshing,
    int CourseCount,
    DateTime? CalculatedAt,
    IReadOnlyCollection<StudentTermAcademicTrend> TermTrend,
    StudentAcademicMetrics Metrics);

internal sealed record StudentAcademicMetrics(
    AcademicMetric Gpa,
    AcademicMetric WeightedAverageScore,
    AcademicMetric AverageScore);

internal sealed record StudentAcademicAggregate(
    Guid StudentId,
    Guid ClassId,
    Guid MajorId,
    Guid CollegeId,
    int CourseCount,
    decimal? Gpa,
    decimal? WeightedAverageScore,
    decimal? AverageScore)
{
    public static StudentAcademicAggregate Empty(
        Guid studentId,
        Guid classId,
        Guid majorId,
        Guid collegeId) => new(studentId, classId, majorId, collegeId, 0, null, null, null);
}

internal sealed record AcademicMetric(
    decimal? Value,
    AcademicRank ClassRank,
    AcademicRank MajorRank,
    AcademicRank CollegeRank)
{
    public static AcademicMetric Create(
        decimal? value,
        IReadOnlyCollection<StudentAcademicAggregate> students,
        Func<StudentAcademicAggregate, decimal?> selector,
        StudentAcademicAggregate current) => new(
            value.HasValue ? Math.Round(value.Value, 2, MidpointRounding.AwayFromZero) : null,
            Rank(value, students.Where(x => x.ClassId == current.ClassId), selector),
            Rank(value, students.Where(x => x.MajorId == current.MajorId), selector),
            Rank(value, students.Where(x => x.CollegeId == current.CollegeId), selector));

    private static AcademicRank Rank(
        decimal? value,
        IEnumerable<StudentAcademicAggregate> peers,
        Func<StudentAcademicAggregate, decimal?> selector)
    {
        var values = peers.Select(selector).Where(x => x.HasValue).Select(x => x!.Value).ToList();
        if (!value.HasValue) return new AcademicRank(null, values.Count);
        return new AcademicRank(values.Count(x => x > value.Value) + 1, values.Count);
    }
}

internal sealed record AcademicRank(int? Rank, int PeerCount);

internal sealed record StudentTermAcademicTrend(
    Guid AcademicTermId,
    string TermName,
    int CourseCount,
    decimal? Gpa,
    decimal? WeightedAverageScore,
    decimal? AverageScore);
