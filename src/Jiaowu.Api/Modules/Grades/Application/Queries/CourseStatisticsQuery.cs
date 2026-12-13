using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Grades.Application.Queries;

internal sealed record ScoreRange(string Range, int Count);
internal sealed record GradeStatistics(
    CourseGradeStatisticScope Scope, Guid? ScopeEntityId, int StudentCount, int PassedCount,
    decimal HighestScore, decimal AverageScore, decimal LowestScore, decimal PassRate,
    DateTime CalculatedAt, IReadOnlyList<ScoreRange> Distribution);
internal sealed record ClassStatistics(Guid ClassId, string ClassName, GradeStatistics? Statistics);
internal sealed record CourseStatistics(
    string CourseName, string CourseCode, string TermName, bool IsRefreshing,
    GradeStatistics? Class, IReadOnlyList<ClassStatistics> Classes, GradeStatistics? Major,
    GradeStatistics? College, GradeStatistics? University);

internal sealed class CourseStatisticsQuery(
    AppDbContext db, GradeSheetAccess access, ICurrentUserDataScope currentUserDataScope, IAppCache cache)
{
    public async Task<(bool Forbidden, CourseStatistics? Data)> ExecuteAsync(
        Guid id, CancellationToken cancellationToken)
    {
        var scope = currentUserDataScope.Current;
        var sheet = await db.GradeSheets.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.TeachingTask!.Course!.CollegeId,
                x.TeachingTask!.CourseId,
                x.TeachingTask.AcademicTermId,
                CourseName = x.TeachingTask.Course!.Name,
                CourseCode = x.TeachingTask.Course.Code,
                TermName = x.TeachingTask.AcademicTerm!.Name
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (sheet is null) return (false, null);

        Guid? classId = null;
        Guid? majorId = null;
        Guid? collegeId = null;
        var visibleClasses = new List<(Guid Id, string Name)>();
        if (scope.Scope == DataScope.College)
        {
            collegeId = scope.RestrictedCollegeId;
            if (collegeId == Guid.Empty || !scope.CanAccessCollege(sheet.CollegeId))
                return (true, null);
        }
        else if (scope.Scope == DataScope.Class && scope.IsInRole(SystemRoles.Counselor))
        {
            var allowedClassIds = await db.AdministrativeClasses.AsNoTracking()
                .Where(x => x.CounselorUserId == scope.UserId)
                .Select(x => x.Id)
                .ToListAsync(cancellationToken);
            if (allowedClassIds.Count == 0) return (true, null);
            var visibleClassRows = await db.GradeRecords.AsNoTracking()
                .Where(x => x.GradeSheetId == id &&
                            allowedClassIds.Contains(x.Student!.AdministrativeClassId))
                .Select(x => new
                {
                    Id = x.Student!.AdministrativeClassId,
                    x.Student.AdministrativeClass!.Name,
                    x.Student.AdministrativeClass.MajorId,
                    x.Student.AdministrativeClass.Major!.CollegeId
                })
                .Distinct()
                .OrderBy(x => x.Name)
                .ThenBy(x => x.Id)
                .ToListAsync(cancellationToken);
            if (visibleClassRows.Count == 0) return (true, null);
            visibleClasses.AddRange(visibleClassRows.Select(x => (x.Id, x.Name)));
            // A counselor sees their classes plus the matching major/college
            // benchmarks, never an unrelated class-level statistic.
            classId = visibleClassRows[0].Id;
            majorId = visibleClassRows[0].MajorId;
            collegeId = visibleClassRows[0].CollegeId;
        }
        else if (scope.IsInRole(SystemRoles.Student))
        {
            var student = await db.GradeRecords.AsNoTracking()
                .Where(x => x.GradeSheetId == id &&
                            x.Student!.UserId == scope.UserId &&
                            (x.PublishedAt != null ||
                             x.GradeSheet!.Status == GradeSheetStatus.Published))
                .Select(x => new
                {
                    x.Student!.AdministrativeClassId,
                    ClassName = x.Student.AdministrativeClass!.Name,
                    MajorId = x.Student.AdministrativeClass!.MajorId,
                    CollegeId = x.Student.AdministrativeClass.Major!.CollegeId
                })
                .FirstOrDefaultAsync(cancellationToken);
            if (student is null) return (true, null);
            classId = student.AdministrativeClassId;
            visibleClasses.Add((student.AdministrativeClassId, student.ClassName));
            majorId = student.MajorId;
            collegeId = student.CollegeId;
        }
        else if (scope.Scope != DataScope.All &&
                 !await access.AccessibleSheets().AnyAsync(x => x.Id == id, cancellationToken))
            return (true, null);

        var cacheKey = AppCacheKeys.CourseGradeStatistics(id);
        var statistics = await cache.GetOrCreateAsync(cacheKey, async token =>
        {
            var source = db.CourseGradeStatistics.AsNoTracking()
                .Where(x => x.CourseId == sheet.CourseId &&
                            x.AcademicTermId == sheet.AcademicTermId);
            return await source.Select(x => new
            {
                x.Scope,
                x.ScopeEntityId,
                x.StudentCount,
                x.PassedCount,
                x.Below60Count,
                x.From60To69Count,
                x.From70To79Count,
                x.From80To89Count,
                x.From90To100Count,
                x.HighestScore,
                x.AverageScore,
                x.LowestScore,
                x.PassRate,
                x.CalculatedAt
            }).ToListAsync(token);
        }, AppCacheProfile.Analytics,
        [AppCacheTags.CourseGradeStatistics], cancellationToken);

        GradeStatistics? Find(CourseGradeStatisticScope statisticScope, Guid? entityId)
        {
            var item = statistics.FirstOrDefault(x => x.Scope == statisticScope &&
                x.ScopeEntityId == entityId);
            return item is null ? null : new GradeStatistics(
                item.Scope, item.ScopeEntityId, item.StudentCount, item.PassedCount,
                item.HighestScore, item.AverageScore, item.LowestScore, item.PassRate, item.CalculatedAt,
                [
                    new("0–59", item.Below60Count),
                    new("60–69", item.From60To69Count),
                    new("70–79", item.From70To79Count),
                    new("80–89", item.From80To89Count),
                    new("90–100", item.From90To100Count)
                ]);
        }

        return (false, new CourseStatistics(
            sheet.CourseName, sheet.CourseCode, sheet.TermName, !statistics.Any(),
            classId.HasValue ? Find(CourseGradeStatisticScope.AdministrativeClass, classId) : null,
            visibleClasses.Select(item => new ClassStatistics(
                item.Id, item.Name, Find(CourseGradeStatisticScope.AdministrativeClass, item.Id)))
                .Where(item => item.Statistics is not null).ToArray(),
            majorId.HasValue ? Find(CourseGradeStatisticScope.Major, majorId) : null,
            collegeId.HasValue ? Find(CourseGradeStatisticScope.College, collegeId) : null,
            scope.Scope == DataScope.All || scope.IsInRole(SystemRoles.Student)
                ? Find(CourseGradeStatisticScope.University, null) : null));
    }
}
