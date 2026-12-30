using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.Evaluations.Contracts;

namespace Jiaowu.Api.Modules.Evaluations.Application.Commands;

internal sealed class StudentEvaluationCommands(AppDbContext db, CurrentUserScope scope)
{
    private readonly EvaluationAccess access = new(db, scope);

    internal async Task<EvaluationResult> SubmitEvaluation(
        Guid teachingTaskId,
        SubmitEvaluationRequest request,
        CancellationToken cancellationToken)
    {
        var userId = scope.UserId;
        var studentId = await db.Students
            .Where(s => s.UserId == userId)
            .Select(s => (Guid?)s.Id)
            .FirstOrDefaultAsync(cancellationToken);
        if (!studentId.HasValue)
            return new EvaluationResult.Conflict(SharedResourceText.Get("Exams.StudentProfile.NotLinked"));

        var setup = await db.EvaluationSetups
            .Include(x => x.Dimensions)
            .FirstOrDefaultAsync(x => x.Id == request.SetupId, cancellationToken);
        if (setup is null) return new EvaluationResult.Missing(SharedResourceText.Get("Evaluations.Messages.PlanNotFound"));
        if (setup.Status != EvaluationSetupStatus.Open)
            return new EvaluationResult.Conflict(SharedResourceText.Get("Evaluations.Messages.EvaluationEnded"));

        if (!await access.EnrolledTasks(studentId.Value).AnyAsync(
                task => task.Id == teachingTaskId && task.AcademicTermId == setup.AcademicTermId, cancellationToken))
            return new EvaluationResult.Missing();

        // Validate against dimensions
        var dimMap = setup.Dimensions.ToDictionary(d => d.Id);
        if (request.Scores.Count != dimMap.Count)
            return new EvaluationResult.Invalid(SharedResourceText.Get("Evaluations.Messages.DimensionCountMismatch"));

        var totalScore = 0;
        foreach (var score in request.Scores)
        {
            if (!dimMap.Remove(score.DimensionId, out var dim))
                return new EvaluationResult.Invalid(SharedResourceText.Get("Evaluations.Messages.InvalidDimension"));
            if (score.Score < 0 || score.Score > dim.MaxScore)
                return new EvaluationResult.Invalid(SharedResourceText.Get("Evaluations.Messages.DimensionScoreOutOfRange", dim.Name, dim.MaxScore));
            totalScore += score.Score;
        }

        // Check duplicate
        var exists = await db.EvaluationRecords.AnyAsync(
            x => x.EvaluationSetupId == setup.Id &&
                 x.StudentId == studentId.Value &&
                 x.TeachingTaskId == teachingTaskId,
            cancellationToken);
        if (exists) return new EvaluationResult.Conflict(SharedResourceText.Get("Evaluations.Messages.CourseAlreadyEvaluated"));

        var record = new EvaluationRecord
        {
            EvaluationSetupId = setup.Id,
            StudentId = studentId.Value,
            TeachingTaskId = teachingTaskId,
            SubmittedAt = DateTime.UtcNow,
            Scores = request.Scores.Select(s => new EvaluationScore
            {
                EvaluationDimensionId = s.DimensionId,
                Score = s.Score
            }).ToList()
        };
        db.EvaluationRecords.Add(record);
        await db.SaveChangesAsync(cancellationToken);

        return new EvaluationResult.Data(new { record.Id, TotalScore = totalScore });
    }
}
