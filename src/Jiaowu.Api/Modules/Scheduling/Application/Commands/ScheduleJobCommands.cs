using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Scheduling.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;
using Jiaowu.Api.Domain.System;
using static Jiaowu.Api.Modules.Scheduling.Application.Commands.ScheduleDrafts;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

internal sealed class ScheduleJobCommands(AppDbContext db, ScheduleJobResponses responses, IStringLocalizer<SharedResource>? localizer)
{
    private readonly ScheduleDrafts drafts = new(db);

    public Task<ScheduleResult> PublishPlan(
        Guid id,
        Guid? requestedByUserId,
        CancellationToken cancellationToken) =>
        EnqueueAsync(db, lookupOnly => PublishPlanCore(id, requestedByUserId, lookupOnly, cancellationToken), cancellationToken);

    private async Task<ScheduleResult> PublishPlanCore(
        Guid id,
        Guid? requestedByUserId,
        bool lookupOnly,
        CancellationToken cancellationToken)
    {
        if (await drafts.HasActiveAutomaticScheduleJobAsync(id, cancellationToken))
            return AutomaticScheduleRunningProblem();
        var plan = await db.SchedulePlans.AsNoTracking()
            .Select(x => new
            {
                x.Id,
                x.AcademicTermId,
                x.Status,
                HasEntries = x.Entries.Any()
            })
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (plan is null) return ScheduleResult.Missing();
        if (plan.Status != SchedulePlanStatus.Draft)
            return ScheduleResult.Conflict(SharedResourceText.Get("Schedules.Plan.PublishDraftOnly"));
        if (!plan.HasEntries)
            return ScheduleResult.Conflict(SharedResourceText.Get("Schedules.Plan.EntryRequired"));

        var existing = await db.SchedulePublishJobs.AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.ActiveAcademicTermId == plan.AcademicTermId,
                cancellationToken);
        if (existing is not null)
        {
            if (existing.SchedulePlanId != id)
                return ScheduleResult.Conflict(
                    SharedResourceText.Get(localizer, "Schedules.PublishJob.OtherTermPublishing"));
            return ScheduleResult.Queued(responses.ToResponse(existing));
        }

        if (lookupOnly) return ScheduleResult.Conflict(SharedResourceText.Get("Schedules.Job.Changed"));
        var job = new SchedulePublishJob
        {
            SchedulePlanId = id,
            AcademicTermId = plan.AcademicTermId,
            ActiveAcademicTermId = plan.AcademicTermId,
            RequestedByUserId = requestedByUserId,
            CurrentStep = "Schedules.Job.Queued"
        };
        db.SchedulePublishJobs.Add(job);
        db.BackgroundJobOutboxMessages.Add(
            BackgroundJobOutboxMessage.Create(
                BackgroundJobKind.SchedulePublish,
                job.Id));
        return ScheduleResult.Queued(responses.ToResponse(job));
    }

    public Task<ScheduleResult> AutoSchedule(
        Guid planId,
        Guid? requestedByUserId,
        CancellationToken cancellationToken) =>
        EnqueueAsync(db, lookupOnly => AutoScheduleCore(planId, requestedByUserId, lookupOnly, cancellationToken), cancellationToken);

    private async Task<ScheduleResult> AutoScheduleCore(
        Guid planId,
        Guid? requestedByUserId,
        bool lookupOnly,
        CancellationToken cancellationToken)
    {
        var plan = await drafts.DraftPlanAsync(planId, cancellationToken);
        if (plan is null) return ScheduleResult.Missing();
        if (await drafts.HasActiveSchedulePublishJobAsync(planId, cancellationToken))
            return SchedulePublishRunningProblem();

        var existing = await db.AutomaticScheduleJobs.AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.ActiveSchedulePlanId == planId,
                cancellationToken);
        if (existing is not null)
        {
            return ScheduleResult.Queued(responses.ToResponse(existing));
        }

        if (lookupOnly) return ScheduleResult.Conflict(SharedResourceText.Get("Schedules.Job.Changed"));
        var job = new AutomaticScheduleJob
        {
            SchedulePlanId = planId,
            ActiveSchedulePlanId = planId,
            RequestedByUserId = requestedByUserId
        };
        db.AutomaticScheduleJobs.Add(job);
        db.BackgroundJobOutboxMessages.Add(
            BackgroundJobOutboxMessage.Create(
                BackgroundJobKind.AutomaticSchedule,
                job.Id));
        return ScheduleResult.Queued(responses.ToResponse(job));
    }

    private static async Task<ScheduleResult> EnqueueAsync(
        AppDbContext db, Func<bool, Task<ScheduleResult>> change, CancellationToken token)
    {
        try
        {
            return await ScheduleTransaction.ExecuteCoreAsync(db, () => change(false), token);
        }
        catch (DbUpdateException ex) when (ex.InnerException is
            MySql.Data.MySqlClient.MySqlException { Number: 1062 } or
            Microsoft.Data.Sqlite.SqliteException { SqliteExtendedErrorCode: 2067 })
        {
            // A competing submission can win the active-job index. Recheck the draft and
            // competing jobs in a fresh transaction, after the losing outbox row was rolled back.
            return await ScheduleTransaction.ExecuteCoreAsync(db, () => change(true), token);
        }
    }
}
