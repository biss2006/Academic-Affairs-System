using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.Evaluations.Contracts;

namespace Jiaowu.Api.Modules.Evaluations.Application.Queries;

internal sealed class ImprovementQueries(AppDbContext db, CurrentUserScope scope)
{
    private readonly EvaluationAccess access = new(db, scope);

    internal async Task<EvaluationResult> GetClosureTasks(Guid? termId, CancellationToken cancellationToken)
    {
        var query = access.ScopedTeachingTasks().AsNoTracking();
        if (termId.HasValue) query = query.Where(x => x.AcademicTermId == termId.Value);
        else query = query.Where(x => x.AcademicTerm!.IsCurrent);

        var currentUserId = scope.UserId;
        var tasks = await query.OrderBy(x => x.Course!.Code).ThenBy(x => x.TaskNumber)
            .Select(x => new
            {
                x.Id, x.AcademicTermId, TermName = x.AcademicTerm!.Name, x.TaskNumber,
                CourseName = x.Course!.Name, CourseCode = x.Course.Code,
                TeacherNames = x.Teachers.OrderByDescending(t => t.IsPrimary).Select(t => t.Teacher!.Name),
                IsMyTeaching = x.Teachers.Any(t => t.Teacher!.UserId == currentUserId)
            }).ToListAsync(cancellationToken);
        return new EvaluationResult.Data(tasks);
    }

    internal async Task<EvaluationResult> GetMyImprovementPlans(CancellationToken cancellationToken)
    {
        var teacherId = await access.CurrentTeacherId(cancellationToken);
        if (!teacherId.HasValue) return new EvaluationResult.Conflict(SharedResourceText.Get("Evaluations.Messages.TeacherNotLinked"));
        return new EvaluationResult.Data(await PlanSummary(db.TeachingImprovementPlans.AsNoTracking()
            .Where(x => x.TeacherId == teacherId.Value)
            .OrderByDescending(x => x.AcademicTerm!.StartDate))
            .ToListAsync(cancellationToken));
    }

    internal async Task<EvaluationResult> GetClosureTracking(Guid? termId, CancellationToken cancellationToken)
    {
        var plans = db.TeachingImprovementPlans.AsNoTracking().Where(x => scope.RestrictedCollegeId == null || x.TeachingTask!.Course!.CollegeId == scope.RestrictedCollegeId);
        if (termId.HasValue) plans = plans.Where(x => x.AcademicTermId == termId.Value);
        var planRows = await PlanSummary(plans.OrderByDescending(x => x.AcademicTerm!.StartDate))
            .ToListAsync(cancellationToken);
        var observations = db.TeachingObservationEvaluations.AsNoTracking().Where(x => scope.RestrictedCollegeId == null || x.TeachingTask!.Course!.CollegeId == scope.RestrictedCollegeId);
        if (termId.HasValue) observations = observations.Where(x => x.AcademicTermId == termId.Value);
        var observationStats = await observations.GroupBy(x => x.Source).Select(g => new { Source = g.Key.ToString(), Count = g.Count(), AverageScore = Math.Round(g.Average(x => (double)x.Score), 1) }).ToListAsync(cancellationToken);
        return new EvaluationResult.Data(new { Plans = planRows, ObservationStats = observationStats, TotalPlans = planRows.Count, ReviewedPlans = planRows.Count(x => x.Status == ImprovementPlanStatus.Reviewed.ToString()) });
    }

    private static IQueryable<ClosurePlanSummary> PlanSummary(IQueryable<TeachingImprovementPlan> query) => query.Select(x => new ClosurePlanSummary(
        x.Id, x.AcademicTermId, x.AcademicTerm!.Name, x.AcademicTerm.StartDate, x.TeachingTaskId, x.TeachingTask!.TaskNumber,
        x.TeachingTask.Course!.Name, x.Teacher.Name, x.ProblemSummary, x.Actions, x.DueDate, x.Status.ToString(),
        x.Reviews.OrderByDescending(r => r.ReviewedAt).Select(r => r.Comment).FirstOrDefault(), x.Reviews.Any()));
}
