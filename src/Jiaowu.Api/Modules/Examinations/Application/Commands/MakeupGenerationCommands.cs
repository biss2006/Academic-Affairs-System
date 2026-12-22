using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Examinations.Application.Queries;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Examinations.Application.Commands;

internal sealed class MakeupGenerationCommands(AppDbContext db)
{
    public Task<ExamResult> EnqueueAsync(Guid id, Guid userId, CancellationToken token) =>
        CommandTransaction.ExecuteAsync(db, async () =>
        {
            var plan = await db.MakeupExamPlans.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, token);
            if (plan is null) return ExamResult.Missing();
            if (plan.Status != MakeupExamPlanStatus.Draft)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Plan.DraftOnlyForAutomaticGeneration"));
            var queries = new ExamJobQueries(db, true);
            if (await queries.FindActiveArrangementJobAsync(id, token) is not null)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Plan.ArrangementRunningCannotGenerate"));
            if (await queries.FindActivePublishJobAsync(id, token) is not null)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Plan.PublishAlreadyRunning"));
            var active = await queries.ActiveGenerationAsync(id, token);
            if (active is not null)
                return ExamResult.Found(new
                {
                    jobId = active.Id,
                    status = active.Status.ToString(),
                    message = SharedResourceText.Get("MakeupExams.Messages.PlanTaskRunning")
                });

            var job = new MakeupExamAutoJob { MakeupExamPlanId = id, RequestedByUserId = userId };
            db.MakeupExamAutoJobs.Add(job);
            db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(BackgroundJobKind.MakeupExamAuto, job.Id));
            return new ExamResult(ExamStatus.Queued, new ExamJobReceipt(job.Id, job.Status.ToString(),
                SharedResourceText.Get("MakeupExams.Messages.PlanTaskRunning")));
        }, result => result.Status == ExamStatus.Queued, null, token);
}
