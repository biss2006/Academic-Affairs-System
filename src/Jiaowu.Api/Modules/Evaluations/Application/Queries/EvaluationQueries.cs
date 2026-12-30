using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.Evaluations.Contracts;

namespace Jiaowu.Api.Modules.Evaluations.Application.Queries;

internal sealed class EvaluationQueries(AppDbContext db, CurrentUserScope scope)
{
    private readonly EvaluationAccess access = new(db, scope);

    internal async Task<EvaluationResult> GetSetups(CancellationToken cancellationToken)
    {
        var setups = await db.EvaluationSetups.AsNoTracking()
            .Include(x => x.Dimensions.OrderBy(d => d.SortOrder))
            .Include(x => x.AcademicTerm)
            .OrderByDescending(x => x.AcademicTerm!.StartDate)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.Status,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                TermIsCurrent = x.AcademicTerm.IsCurrent,
                TermIsArchived = x.AcademicTerm.IsArchived,
                x.StartsAt,
                x.EndsAt,
                Dimensions = x.Dimensions.Select(d => new
                {
                    d.Id,
                    d.Name,
                    d.MaxScore,
                    d.SortOrder
                }),
                RecordCount = x.Records.Count,
                x.CreatedAt
            })
            .ToListAsync(cancellationToken);
        return new EvaluationResult.Data(setups);
    }

    internal async Task<EvaluationResult> GetMyTasks(CancellationToken cancellationToken)
    {
        var userId = scope.UserId;
        var studentId = await db.Students
            .Where(s => s.UserId == userId)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (!studentId.HasValue)
            return new EvaluationResult.Conflict(SharedResourceText.Get("Exams.StudentProfile.NotLinked"));

        // Find open evaluation setups
        var openSetups = await db.EvaluationSetups.AsNoTracking()
            .Where(x => x.Status == EvaluationSetupStatus.Open)
            .Select(x => new { x.Id, x.AcademicTermId })
            .ToListAsync(cancellationToken);

        if (openSetups.Count == 0)
            return new EvaluationResult.Data(new { Setups = Array.Empty<object>(), Tasks = Array.Empty<object>() });

        // Find enrolled teaching tasks for the student in those terms
        var termIds = openSetups.Select(x => x.AcademicTermId).ToHashSet();
        var enrollments = await access.Enrollments(studentId.Value)
            .WhereIn(
                termIds,
                e => e.CourseSelectionOffering!.TeachingTask!.AcademicTermId)
            .Select(e => new
            {
                e.CourseSelectionOffering!.TeachingTaskId,
                e.CourseSelectionOffering.TeachingTask!.AcademicTermId,
                e.CourseSelectionOffering.TeachingTask.TaskNumber,
                TaskName = e.CourseSelectionOffering.TeachingTask.Name,
                CourseCode = e.CourseSelectionOffering.TeachingTask.Course!.Code,
                CourseName = e.CourseSelectionOffering.TeachingTask.Course.Name,
                TeacherNames = e.CourseSelectionOffering.TeachingTask.Teachers
                    .OrderByDescending(t => t.IsPrimary)
                    .Select(t => t.Teacher!.Name)
            })
            .ToListAsync(cancellationToken);

        // Check which tasks have already been evaluated
        var setupIds = openSetups.Select(s => s.Id).ToArray();
        var evaluatedIds = await db.EvaluationRecords.AsNoTracking()
            .Where(r => r.StudentId == studentId.Value)
            .WhereIn(setupIds, r => r.EvaluationSetupId)
            .Select(r => r.TeachingTaskId)
            .ToHashSetAsync(cancellationToken);

        var tasks = enrollments.Select(e => new
        {
            e.TeachingTaskId,
            e.AcademicTermId,
            e.TaskNumber,
            e.TaskName,
            e.CourseCode,
            e.CourseName,
            e.TeacherNames,
            SetupId = openSetups.First(s => s.AcademicTermId == e.AcademicTermId).Id,
            IsEvaluated = evaluatedIds.Contains(e.TeachingTaskId)
        }).ToList();

        return new EvaluationResult.Data(new { Tasks = tasks });
    }

    internal async Task<EvaluationResult> GetEvaluationForm(
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        var userId = scope.UserId;
        var studentId = await db.Students
            .Where(s => s.UserId == userId)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (!studentId.HasValue)
            return new EvaluationResult.Conflict(SharedResourceText.Get("Exams.StudentProfile.NotLinked"));

        var task = await access.EnrolledTasks(studentId.Value)
            .Where(x => x.Id == teachingTaskId)
            .Select(x => new
            {
                x.Id,
                x.TaskNumber,
                x.Name,
                x.AcademicTermId,
                CourseCode = x.Course!.Code,
                CourseName = x.Course.Name,
                TeacherNames = x.Teachers
                    .OrderByDescending(t => t.IsPrimary)
                    .Select(t => t.Teacher!.Name)
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (task is null) return new EvaluationResult.Missing();

        var setup = await db.EvaluationSetups.AsNoTracking()
            .Include(x => x.Dimensions.OrderBy(d => d.SortOrder))
            .Where(x => x.AcademicTermId == task.AcademicTermId &&
                        x.Status == EvaluationSetupStatus.Open)
            .FirstOrDefaultAsync(cancellationToken);
        if (setup is null) return new EvaluationResult.Conflict(SharedResourceText.Get("Evaluations.Messages.NoOpenEvaluation"));

        // Check if already evaluated
        var exists = await db.EvaluationRecords.AnyAsync(
            x => x.EvaluationSetupId == setup.Id &&
                 x.StudentId == studentId.Value &&
                 x.TeachingTaskId == teachingTaskId,
            cancellationToken);
        if (exists) return new EvaluationResult.Conflict(SharedResourceText.Get("Evaluations.Messages.CourseAlreadyEvaluated"));

        return new EvaluationResult.Data(new
        {
            SetupId = setup.Id,
            setup.Name,
            Dimensions = setup.Dimensions.Select(d => new
            {
                d.Id,
                d.Name,
                d.MaxScore,
                d.SortOrder
            }),
            Task = task
        });
    }
}
