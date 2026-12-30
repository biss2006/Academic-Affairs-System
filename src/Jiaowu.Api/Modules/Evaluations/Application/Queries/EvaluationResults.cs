using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.Evaluations.Contracts;

namespace Jiaowu.Api.Modules.Evaluations.Application.Queries;

internal sealed class EvaluationResults(AppDbContext db, CurrentUserScope scope)
{
    private readonly EvaluationAccess access = new(db, scope);

    internal async Task<EvaluationResult> GetMyResults(CancellationToken cancellationToken)
    {
        var teacherId = await access.CurrentTeacherId(cancellationToken);
        if (!teacherId.HasValue)
            return new EvaluationResult.Conflict(SharedResourceText.Get("Evaluations.Messages.TeacherNotLinked"));

        var taskIds = await db.TeachingTaskTeachers
            .Where(x => x.TeacherId == teacherId.Value)
            .Select(x => x.TeachingTaskId)
            .ToListAsync(cancellationToken);

        if (taskIds.Count == 0)
            return new EvaluationResult.Data(new { Tasks = Array.Empty<object>() });

        var taskSummaries = await db.EvaluationRecords.AsNoTracking()
            .WhereIn(taskIds, record => record.TeachingTaskId)
            .Where(record => record.EvaluationSetup!.Status == EvaluationSetupStatus.Closed)
            .GroupBy(record => new
            {
                record.EvaluationSetupId,
                SetupName = record.EvaluationSetup!.Name,
                SetupStartDate = record.EvaluationSetup.AcademicTerm!.StartDate,
                record.TeachingTaskId,
                TaskNumber = record.TeachingTask!.TaskNumber,
                TaskName = record.TeachingTask.Name,
                record.TeachingTask.AcademicTermId,
                CourseCode = record.TeachingTask.Course!.Code,
                CourseName = record.TeachingTask.Course.Name
            })
            .Select(group => new
            {
                group.Key,
                StudentCount = group.Count(),
                AverageTotal = group.Average(record =>
                    record.Scores.Sum(score => score.Score))
            })
            .OrderByDescending(x => x.Key.SetupStartDate)
            .ThenBy(x => x.Key.CourseCode)
            .ThenBy(x => x.Key.TaskNumber)
            .ToListAsync(cancellationToken);

        var dimensionSummaries = await (
            from score in db.EvaluationScores.AsNoTracking()
            join record in db.EvaluationRecords.AsNoTracking()
                on score.EvaluationRecordId equals record.Id
            join dimension in db.EvaluationDimensions.AsNoTracking()
                on score.EvaluationDimensionId equals dimension.Id
            where taskIds.Contains(record.TeachingTaskId) &&
                  record.EvaluationSetup!.Status == EvaluationSetupStatus.Closed
            group score by new
            {
                record.EvaluationSetupId,
                record.TeachingTaskId,
                dimension.Id,
                dimension.Name,
                dimension.MaxScore,
                dimension.SortOrder
            }
            into scoreGroup
            select new
            {
                scoreGroup.Key,
                AverageScore = scoreGroup.Average(score => score.Score),
                TotalScore = scoreGroup.Sum(score => score.Score),
                Count = scoreGroup.Count()
            })
            .ToListAsync(cancellationToken);

        var dimensionsByTask = dimensionSummaries
            .GroupBy(item => (item.Key.EvaluationSetupId, item.Key.TeachingTaskId))
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyCollection<TeacherEvaluationDimensionResult>)group
                    .OrderBy(item => item.Key.SortOrder)
                    .Select(item => new TeacherEvaluationDimensionResult(
                        item.Key.Id,
                        item.Key.Name,
                        item.Key.MaxScore,
                        Math.Round((double)item.AverageScore, 1),
                        item.TotalScore,
                        item.Count))
                    .ToArray());
        var result = taskSummaries.Select(item => new TeacherEvaluationTaskResult(
            item.Key.EvaluationSetupId,
            item.Key.SetupName,
            new TeacherEvaluationTask(
                item.Key.TeachingTaskId,
                item.Key.TaskNumber,
                item.Key.TaskName,
                item.Key.AcademicTermId,
                item.Key.CourseCode,
                item.Key.CourseName),
            item.StudentCount,
            Math.Round((double)item.AverageTotal, 1),
            dimensionsByTask.GetValueOrDefault(
                (item.Key.EvaluationSetupId, item.Key.TeachingTaskId),
                Array.Empty<TeacherEvaluationDimensionResult>())))
            .ToArray();

        return new EvaluationResult.Data(new { Tasks = result });
    }

    internal async Task<EvaluationResult> GetSetupResults(
        Guid id,
        CancellationToken cancellationToken)
    {
        var setup = await db.EvaluationSetups.AsNoTracking()
            .Include(x => x.Dimensions.OrderBy(d => d.SortOrder))
            .Include(x => x.AcademicTerm)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (setup is null) return new EvaluationResult.Missing();

        var visibleTasks = access.ScopedTeachingTasks();
        if (scope.Scope == DataScope.Self && setup.Status != EvaluationSetupStatus.Closed)
            visibleTasks = visibleTasks.Where(_ => false);

        var records = await db.EvaluationRecords.AsNoTracking()
            .Where(r => visibleTasks.Any(t => t.Id == r.TeachingTaskId))
            .Where(r => r.EvaluationSetupId == id)
            .Include(r => r.Scores)
            .Include(r => r.TeachingTask)
            .ThenInclude(t => t!.Course)
            .ThenInclude(c => c!.College)
            .Include(r => r.TeachingTask)
            .ThenInclude(t => t!.Teachers)
            .ThenInclude(a => a.Teacher)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);

        // By teaching task
        var byTask = records
            .GroupBy(r => new
            {
                r.TeachingTaskId,
                r.TeachingTask!.TaskNumber,
                TaskName = r.TeachingTask.Name,
                CourseName = r.TeachingTask.Course!.Name,
                CollegeName = r.TeachingTask.Course.College!.Name,
                TeacherNames = string.Join("、",
                    r.TeachingTask.Teachers
                        .OrderByDescending(t => t.IsPrimary)
                        .Select(t => t.Teacher!.Name))
            })
            .Select(g =>
            {
                var dimAvgs = setup.Dimensions.Select(dim =>
                {
                    var scores = g
                        .SelectMany(r => r.Scores)
                        .Where(s => s.EvaluationDimensionId == dim.Id)
                        .Select(s => (double)s.Score)
                        .ToList();
                    return new
                    {
                        DimensionName = dim.Name,
                        AverageScore = scores.Count > 0
                            ? Math.Round(scores.Average(), 1) : 0,
                        Count = scores.Count
                    };
                }).ToList();

                var totals = g.Select(r => (double)r.Scores.Sum(s => s.Score)).ToList();
                return new
                {
                    g.Key.TeachingTaskId,
                    g.Key.TaskNumber,
                    g.Key.TaskName,
                    g.Key.CourseName,
                    g.Key.CollegeName,
                    g.Key.TeacherNames,
                    StudentCount = g.Count(),
                    AverageTotal = totals.Count > 0
                        ? Math.Round(totals.Average(), 1) : 0,
                    Dimensions = dimAvgs
                };
            })
            .OrderByDescending(x => x.AverageTotal)
            .ToList();

        return new EvaluationResult.Data(new
        {
            Setup = new
            {
                setup.Id,
                setup.Name,
                setup.Status,
                TermName = setup.AcademicTerm!.Name,
                setup.StartsAt,
                setup.EndsAt,
                Dimensions = setup.Dimensions.Select(d => new
                {
                    d.Id,
                    d.Name,
                    d.MaxScore,
                    d.SortOrder
                })
            },
            ByTask = byTask,
            TotalRecords = records.Count,
            DistinctTasks = byTask.Count,
            DistinctStudents = records.Select(r => r.StudentId).Distinct().Count()
        });
    }
}
