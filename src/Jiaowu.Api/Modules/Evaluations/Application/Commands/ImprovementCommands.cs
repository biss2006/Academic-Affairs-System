using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.Evaluations.Contracts;

namespace Jiaowu.Api.Modules.Evaluations.Application.Commands;

internal sealed class ImprovementCommands(AppDbContext db, CurrentUserScope scope)
{
    private readonly EvaluationAccess access = new(db, scope);

    internal async Task<EvaluationResult> SubmitObservation(
        TeachingObservationRequest request, CancellationToken cancellationToken)
    {
        if (request.Score is < 0 or > 100) return new EvaluationResult.Invalid(SharedResourceText.Get("Evaluations.Messages.ScoreOutOfRange"));
        if (string.IsNullOrWhiteSpace(request.Recommendation)) return new EvaluationResult.Invalid(SharedResourceText.Get("Evaluations.Messages.SuggestionRequired"));
        if (!Enum.IsDefined(request.Source)) return new EvaluationResult.Denied();
        var canSupervise = scope.Roles.Any(role => role is SystemRoles.SuperAdmin or SystemRoles.AcademicAdmin or SystemRoles.CollegeAdmin or SystemRoles.Leader);
        if (request.Source == EvaluationSource.Supervision && !canSupervise) return new EvaluationResult.Denied();
        if (request.Source == EvaluationSource.Peer && !scope.IsInRole(SystemRoles.Teacher)) return new EvaluationResult.Denied();

        var task = await access.ScopedTeachingTasks().AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.TeachingTaskId, cancellationToken);
        if (task is null) return new EvaluationResult.Missing(SharedResourceText.Get("Evaluations.Messages.ClassUnavailable"));
        var isMyTeaching = await db.TeachingTaskTeachers.AnyAsync(x => x.TeachingTaskId == task.Id && x.Teacher!.UserId == scope.UserId, cancellationToken);
        if (isMyTeaching) return new EvaluationResult.Conflict(SharedResourceText.Get("Evaluations.Messages.CannotEvaluateOwnClass"));
        var duplicate = await db.TeachingObservationEvaluations.AnyAsync(x => x.TeachingTaskId == task.Id && x.EvaluatorUserId == scope.UserId && x.Source == request.Source, cancellationToken);
        if (duplicate) return new EvaluationResult.Conflict(SharedResourceText.Get("Evaluations.Messages.EvaluationTypeAlreadySubmitted"));

        db.TeachingObservationEvaluations.Add(new TeachingObservationEvaluation
        {
            AcademicTermId = task.AcademicTermId, TeachingTaskId = task.Id, EvaluatorUserId = scope.UserId,
            Source = request.Source, Score = request.Score, Strengths = request.Strengths.Trim(),
            Issues = request.Issues.Trim(), Recommendation = request.Recommendation.Trim(), SubmittedAt = DateTime.UtcNow
        });
        await db.SaveChangesAsync(cancellationToken);
        return new EvaluationResult.Saved();
    }

    internal async Task<EvaluationResult> CreateImprovementPlan(TeachingImprovementPlanRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ProblemSummary) || string.IsNullOrWhiteSpace(request.Actions))
            return new EvaluationResult.Invalid(SharedResourceText.Get("Evaluations.Messages.ImprovementFieldsRequired"));
        var teacherId = await access.CurrentTeacherId(cancellationToken);
        if (!teacherId.HasValue) return new EvaluationResult.Conflict(SharedResourceText.Get("Evaluations.Messages.TeacherNotLinked"));
        var task = await access.ScopedTeachingTasks().AsNoTracking()
            .Where(t => t.Id == request.TeachingTaskId && t.Teachers.Any(a => a.TeacherId == teacherId.Value))
            .Select(t => new { t.Id, t.AcademicTermId })
            .FirstOrDefaultAsync(cancellationToken);
        if (task is null) return new EvaluationResult.Missing();
        if (await db.TeachingImprovementPlans.AnyAsync(x => x.TeachingTaskId == task.Id && x.TeacherId == teacherId.Value, cancellationToken))
            return new EvaluationResult.Conflict(SharedResourceText.Get("Evaluations.Messages.ImprovementPlanExists"));
        var plan = new TeachingImprovementPlan { AcademicTermId = task.AcademicTermId, TeachingTaskId = task.Id, TeacherId = teacherId.Value,
            ProblemSummary = request.ProblemSummary.Trim(), Actions = request.Actions.Trim(), DueDate = request.DueDate,
            Status = ImprovementPlanStatus.Submitted, SubmittedAt = DateTime.UtcNow };
        db.TeachingImprovementPlans.Add(plan);
        await db.SaveChangesAsync(cancellationToken);
        return new EvaluationResult.Created(plan.Id);
    }

    internal async Task<EvaluationResult> CompleteImprovementPlan(Guid id, CancellationToken cancellationToken)
    {
        var teacherId = await access.CurrentTeacherId(cancellationToken);
        var plan = await db.TeachingImprovementPlans.FirstOrDefaultAsync(x => x.Id == id && x.TeacherId == teacherId, cancellationToken);
        if (plan is null) return new EvaluationResult.Missing();
        if (plan.Status is ImprovementPlanStatus.Reviewed or ImprovementPlanStatus.Completed) return new EvaluationResult.Conflict(SharedResourceText.Get("Evaluations.Messages.ImprovementPlanCompleted"));
        plan.Status = ImprovementPlanStatus.Completed;
        await db.SaveChangesAsync(cancellationToken);
        return new EvaluationResult.Saved();
    }

    internal async Task<EvaluationResult> ReviewImprovementPlan(Guid id, TeachingImprovementReviewRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Comment)) return new EvaluationResult.Invalid(SharedResourceText.Get("Evaluations.Messages.FollowUpCommentRequired"));
        var plan = await db.TeachingImprovementPlans.Include(x => x.TeachingTask).ThenInclude(x => x!.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (plan is null || !scope.CanAccessCollege(plan.TeachingTask!.Course!.CollegeId)) return new EvaluationResult.Missing();
        if (plan.Status != ImprovementPlanStatus.Completed) return new EvaluationResult.Conflict(SharedResourceText.Get("Evaluations.Messages.TeacherCompletionRequired"));
        plan.Status = request.IsApproved ? ImprovementPlanStatus.Reviewed : ImprovementPlanStatus.Rework;
        db.TeachingImprovementReviews.Add(new TeachingImprovementReview { TeachingImprovementPlanId = plan.Id, ReviewerUserId = scope.UserId, IsApproved = request.IsApproved, Comment = request.Comment.Trim(), ReviewedAt = DateTime.UtcNow });
        await db.SaveChangesAsync(cancellationToken);
        return new EvaluationResult.Saved();
    }
}
