using System.Text.Json;
using Jiaowu.Api.Infrastructure.Exams;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Infrastructure.Notifications.NotificationText;

namespace Jiaowu.Api.Modules.Examinations.Application.Commands;

internal sealed class ArrangeExamJob(
    AppDbContext db, ExamArrangementService formal, MakeupExamArrangementService makeup)
{
    public async Task<bool> ExecuteAsync(Guid id, CancellationToken token)
    {
        await db.ExamArrangementJobs.Where(x => x.Id == id && x.Status == ExamArrangementJobStatus.Queued)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, ExamArrangementJobStatus.Running)
                .SetProperty(x => x.StartedAt, DateTime.UtcNow)
                .SetProperty(x => x.CurrentStep, x => x.Kind == ExamArrangementKind.FormalExam
                    ? "Exams.Job.ArrangeRunning" : "Exams.Job.MakeupRunning"), token);

        var status = await CommandTransaction.ExecuteAsync(db, async () =>
        {
            var job = await db.ExamArrangementJobs.SingleOrDefaultAsync(x => x.Id == id &&
                x.Status == ExamArrangementJobStatus.Running, token);
            if (job is null) return (ExamArrangementJobStatus?)null;

            var result = await ArrangeAsync(job, token);
            if (!result.Success)
            {
                // Arrangement may have staged room removals before detecting a missing assignment.
                db.ChangeTracker.Clear();
                db.ExamArrangementJobs.Attach(job);
            }
            job.ActivePlanId = null;
            job.CompletedAt = DateTime.UtcNow;
            job.Status = result.Success ? ExamArrangementJobStatus.Succeeded : ExamArrangementJobStatus.Failed;
            job.CurrentStep = result.Success ? "Exams.Job.ArrangeDone" : "Exams.Job.ArrangeFailed";
            job.ProcessedSessions = result.Success ? job.TotalSessions : 0;
            job.ResultMessage = result.Success ? ExamJobText.Store(result.Summary, result.Details) : null;
            job.ErrorMessage = result.Success ? null : ExamJobText.Store(result.Summary);
            return job.Status;
        }, value => value.HasValue, null, token);
        return status == ExamArrangementJobStatus.Succeeded;
    }

    private async Task<ExamArrangementResult> ArrangeAsync(ExamArrangementJob job, CancellationToken token)
    {
        if (!await AcademicManagerAccess.IsActiveAsync(db, job.RequestedByUserId, token))
            return ExamArrangementResult.Fail(Resource("Exams.Job.ManagerRequired"));
        Guid[]? ids = null;
        if (job.SessionIdsJson is not null)
        {
            try
            {
                ids = JsonSerializer.Deserialize<Guid[]>(job.SessionIdsJson);
            }
            catch (JsonException)
            {
                return ExamArrangementResult.Fail(Resource("Exams.Job.Invalid"));
            }
            if (ids is null || ids.Length is 0 or > 100 || ids.Contains(Guid.Empty))
                return ExamArrangementResult.Fail(Resource("Exams.Job.Invalid"));
        }

        return job.Kind switch
        {
            ExamArrangementKind.FormalExam => await formal.ArrangeAsync(
                job.PlanId, ids, job.AssignClassrooms, job.AssignInvigilators, token),
            ExamArrangementKind.MakeupExam => await makeup.ArrangeAsync(
                job.PlanId, ids, job.AssignClassrooms, job.AssignInvigilators, token),
            _ => ExamArrangementResult.Fail(Resource("Exams.Job.Invalid"))
        };
    }
}
