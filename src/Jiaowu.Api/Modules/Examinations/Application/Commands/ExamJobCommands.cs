using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Examinations.Application.Queries;
using Jiaowu.Api.Modules.Examinations.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Examinations.Application.Commands;

internal sealed record ExamJobReceipt(Guid Id, string Status, string Message);

internal sealed class ExamJobCommands(AppDbContext db, ExamJobQueries queries)
{
    private bool Makeup => queries.ArrangementKind == ExamArrangementKind.MakeupExam;
    private sealed record Plan(bool Draft, int Count);

    private Task<Plan?> FindPlanAsync(Guid id, CancellationToken token) => Makeup
        ? db.MakeupExamPlans.Where(x => x.Id == id)
            .Select(x => new Plan(x.Status == MakeupExamPlanStatus.Draft, x.Sessions.Count)).SingleOrDefaultAsync(token)
        : db.ExamPlans.Where(x => x.Id == id)
            .Select(x => new Plan(x.Status == ExamPlanStatus.Draft, x.Sessions.Count)).SingleOrDefaultAsync(token);

    public Task<ExamResult> ArrangeAsync(Guid id, ExamAutoArrangeRequest? request, Guid userId, CancellationToken token)
    {
        request ??= new ExamAutoArrangeRequest();
        return EnqueueAsync(async () =>
        {
            if (!request.AssignClassrooms && !request.AssignInvigilators)
                return ExamResult.Invalid(SharedResourceText.Get(Makeup
                    ? "MakeupExams.Assignments.RoomOrInvigilatorRequired" : "Exams.Assignments.RoomOrInvigilatorRequired"));
            var ids = (request.SessionIds ?? []).Distinct().ToArray();
            if (ids.Length > 100)
                return ExamResult.Invalid(SharedResourceText.Get(Makeup
                    ? "MakeupExams.Assignments.BatchLimit" : "Exams.Assignments.BatchLimit"));
            var plan = await FindPlanAsync(id, token);
            if (plan is null) return ExamResult.Missing();
            if (!plan.Draft)
                return ExamResult.Conflict(SharedResourceText.Get(Makeup
                    ? "MakeupExams.Plan.DraftOnlyForAutomaticArrangement" : "Exams.Plan.DraftOnlyForAutomaticArrangement"));
            if (ids.Length > 0)
            {
                var count = Makeup
                    ? await db.MakeupExamSessions.Where(x => x.MakeupExamPlanId == id).WhereIn(ids, x => x.Id).CountAsync(token)
                    : await db.ExamSessions.Where(x => x.ExamPlanId == id).WhereIn(ids, x => x.Id).CountAsync(token);
                if (count != ids.Length)
                    return ExamResult.Conflict(SharedResourceText.Get(Makeup
                        ? "MakeupExams.Session.NotInPlan" : "Exams.Session.NotInPlan"));
            }
            if (Makeup && await queries.ActiveGenerationAsync(id, token) is not null)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Plan.GenerationRunningCannotArrange"));
            var existing = await queries.FindActiveArrangementJobAsync(id, token);
            if (existing is not null) return Existing(existing);
            if (await queries.FindActivePublishJobAsync(id, token) is not null) return Publishing();

            var job = new ExamArrangementJob
            {
                Kind = queries.ArrangementKind, PlanId = id, ActivePlanId = id,
                RequestedByUserId = userId,
                AssignClassrooms = request.AssignClassrooms,
                AssignInvigilators = request.AssignInvigilators,
                SessionIdsJson = ids.Length == 0 ? null : JsonSerializer.Serialize(ids),
                TotalSessions = ids.Length == 0 ? plan.Count : ids.Length,
                CurrentStep = "Exams.Job.ArrangeQueued"
            };
            db.ExamArrangementJobs.Add(job);
            db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(BackgroundJobKind.ExamArrangement, job.Id));
            return Receipt(job.Id, job.Status.ToString(), Makeup
                ? "Exams.Job.MakeupArrangeSubmitted" : "Exams.Job.ArrangeSubmitted");
        }, async () => await queries.FindActiveArrangementJobAsync(id, token) is { } job ? Existing(job) : null, token);
    }

    public Task<ExamResult> PublishAsync(Guid id, Guid userId, CancellationToken token) =>
        EnqueueAsync(async () =>
        {
            if (Makeup && await queries.ActiveGenerationAsync(id, token) is not null)
                return ExamResult.Conflict(SharedResourceText.Get("MakeupExams.Messages.PlanTaskRunning"));
            if (await queries.FindActiveArrangementJobAsync(id, token) is not null)
                return ExamResult.Conflict(SharedResourceText.Get(Makeup
                    ? "MakeupExams.Plan.WaitForArrangementBeforePublish" : "Exams.Plan.WaitForArrangementBeforePublish"));
            if (await queries.FindActivePublishJobAsync(id, token) is not null) return Publishing();
            var plan = await FindPlanAsync(id, token);
            if (plan is null) return ExamResult.Missing();
            if (!plan.Draft)
                return ExamResult.Conflict(SharedResourceText.Get(Makeup
                    ? "MakeupExams.Plan.DraftOnlyForPublish" : "Exams.Plan.DraftOnlyForPublish"));
            if (plan.Count == 0)
                return ExamResult.Conflict(SharedResourceText.Get(Makeup
                    ? "MakeupExams.Plan.SessionRequiredForPublish" : "Exams.Plan.SessionRequiredForPublish"));

            var job = new ExamPublishJob
            {
                Kind = queries.PublishKind, PlanId = id, ActivePlanId = id,
                RequestedByUserId = userId,
                CurrentStep = "Exams.Job.PublishQueued"
            };
            db.ExamPublishJobs.Add(job);
            db.BackgroundJobOutboxMessages.Add(BackgroundJobOutboxMessage.Create(BackgroundJobKind.ExamPublish, job.Id));
            return Receipt(job.Id, job.Status.ToString(), Makeup
                ? "Exams.Job.MakeupPublishSubmitted" : "Exams.Job.PublishSubmitted");
        }, async () => await queries.FindActivePublishJobAsync(id, token) is { } job
            ? Receipt(job.Id, job.Status.ToString(), "Exams.Job.PublishExisting") : null, token);

    private ExamResult Publishing() => ExamResult.Conflict(SharedResourceText.Get(Makeup
        ? "MakeupExams.Plan.PublishAlreadyRunning" : "Exams.Plan.PublishAlreadyRunning"));

    private static ExamResult Existing(ExamArrangementJob job) =>
        Receipt(job.Id, job.Status.ToString(), "Exams.Job.ArrangeExisting");

    private static ExamResult Receipt(Guid id, string status, string key) =>
        new(ExamStatus.Queued, new ExamJobReceipt(id, status, SharedResourceText.Get(key)));

    private async Task<ExamResult> EnqueueAsync(
        Func<Task<ExamResult>> change, Func<Task<ExamResult?>> findWinner, CancellationToken token)
    {
        try
        {
            return await CommandTransaction.ExecuteAsync(db, change, x => x.Status == ExamStatus.Queued, null, token);
        }
        catch (DbUpdateException)
        {
            if (await findWinner() is { } existing) return existing;
            throw;
        }
    }
}
