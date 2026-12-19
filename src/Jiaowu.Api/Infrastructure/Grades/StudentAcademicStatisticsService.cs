using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Grades;

/// <summary>
/// Rebuilds the materialized all-term and per-term academic statistics for the
/// students affected by a published course grade sheet.
/// </summary>
public sealed class StudentAcademicStatisticsService(
    AppDbContext db,
    IAppCache cache)
{
    public async Task RefreshForGradeSheetAsync(
        Guid gradeSheetId,
        CancellationToken cancellationToken)
    {
        var studentIds = await db.GradeRecords.AsNoTracking()
            .Where(x => x.GradeSheetId == gradeSheetId)
            .Select(x => x.StudentId)
            .Distinct()
            .ToArrayAsync(cancellationToken);
        await RefreshAsync(studentIds, cancellationToken);
    }

    public async Task RefreshAsync(
        IReadOnlyCollection<Guid> requestedStudentIds,
        CancellationToken cancellationToken)
    {
        if (requestedStudentIds.Count == 0) return;
        await RebuildAsync(requestedStudentIds, cancellationToken);
        await InvalidateCacheAsync(cancellationToken);
    }

    internal ValueTask InvalidateCacheAsync(CancellationToken cancellationToken) =>
        cache.RemoveByTagAsync(AppCacheTags.StudentAcademicStatistics, cancellationToken);

    internal async Task RebuildAsync(
        IReadOnlyCollection<Guid> requestedStudentIds,
        CancellationToken cancellationToken)
    {
        var studentIds = requestedStudentIds.Distinct().ToArray();
        if (studentIds.Length == 0) return;

        var rows = await db.GradeRecords.AsNoTracking()
            .Where(x => x.PublishedAt != null ||
                        x.GradeSheet!.Status == GradeSheetStatus.Published)
            .WhereIn(studentIds, x => x.StudentId)
            .Select(x => new GradeRow(
                x.StudentId,
                x.GradeSheet!.TeachingTask!.AcademicTermId,
                x.GradeSheet.TeachingTask.Course!.Credits,
                x.GradePoint,
                x.TotalScore,
                x.GradeSheet.EvaluationMethod))
            .ToListAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var allStatistics = rows
            .GroupBy(x => x.StudentId)
            .Select(group => CreateAllTerm(group.Key, group, now))
            .ToList();
        var termStatistics = rows
            .GroupBy(x => new { x.StudentId, x.AcademicTermId })
            .Select(group => CreateTerm(group.Key.StudentId, group.Key.AcademicTermId, group, now))
            .ToList();

        await db.StudentAcademicTermStatistics
            .WhereIn(studentIds, x => x.StudentId)
            .ExecuteDeleteAsync(cancellationToken);
        await db.StudentAcademicStatistics
            .WhereIn(studentIds, x => x.StudentId)
            .ExecuteDeleteAsync(cancellationToken);
        if (allStatistics.Count > 0) db.StudentAcademicStatistics.AddRange(allStatistics);
        if (termStatistics.Count > 0) db.StudentAcademicTermStatistics.AddRange(termStatistics);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static StudentAcademicStatistic CreateAllTerm(
        Guid studentId,
        IEnumerable<GradeRow> source,
        DateTime now)
    {
        var metrics = Calculate(source);
        return new StudentAcademicStatistic
        {
            StudentId = studentId,
            CourseCount = metrics.CourseCount,
            Gpa = metrics.Gpa,
            WeightedAverageScore = metrics.WeightedAverageScore,
            AverageScore = metrics.AverageScore,
            CalculatedAt = now
        };
    }

    private static StudentAcademicTermStatistic CreateTerm(
        Guid studentId,
        Guid academicTermId,
        IEnumerable<GradeRow> source,
        DateTime now)
    {
        var metrics = Calculate(source);
        return new StudentAcademicTermStatistic
        {
            StudentId = studentId,
            AcademicTermId = academicTermId,
            CourseCount = metrics.CourseCount,
            Gpa = metrics.Gpa,
            WeightedAverageScore = metrics.WeightedAverageScore,
            AverageScore = metrics.AverageScore,
            CalculatedAt = now
        };
    }

    private static AcademicMetrics Calculate(IEnumerable<GradeRow> source)
    {
        var rows = source.ToArray();
        var gpaRows = rows.Where(x => x.GradePoint.HasValue).ToArray();
        var gpaCredits = gpaRows.Sum(x => x.Credits);
        var scoreRows = rows.Where(x =>
            x.EvaluationMethod == GradeEvaluationMethod.Percentage &&
            x.TotalScore.HasValue).ToArray();
        var scoreCredits = scoreRows.Sum(x => x.Credits);
        return new AcademicMetrics(
            rows.Length,
            Round(gpaCredits == 0 ? null : gpaRows.Sum(x => x.GradePoint!.Value * x.Credits) / gpaCredits),
            Round(scoreCredits == 0 ? null : scoreRows.Sum(x => x.TotalScore!.Value * x.Credits) / scoreCredits),
            Round(scoreRows.Length == 0 ? null : scoreRows.Average(x => x.TotalScore!.Value)));
    }

    private static decimal? Round(decimal? value) => value.HasValue
        ? Math.Round(value.Value, 2, MidpointRounding.AwayFromZero)
        : null;

    private sealed record GradeRow(
        Guid StudentId,
        Guid AcademicTermId,
        decimal Credits,
        decimal? GradePoint,
        decimal? TotalScore,
        GradeEvaluationMethod EvaluationMethod);

    private sealed record AcademicMetrics(
        int CourseCount,
        decimal? Gpa,
        decimal? WeightedAverageScore,
        decimal? AverageScore);
}
