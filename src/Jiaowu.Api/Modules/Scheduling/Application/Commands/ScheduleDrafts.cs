using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

internal sealed class ScheduleDrafts(AppDbContext db)
{
    public async Task<SchedulePlan?> DraftPlanAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        await db.SchedulePlans.FirstOrDefaultAsync(
            x => x.Id == id && x.Status == SchedulePlanStatus.Draft,
            cancellationToken);

    public Task<bool> HasActiveAutomaticScheduleJobAsync(
        Guid planId,
        CancellationToken cancellationToken) =>
        db.AutomaticScheduleJobs.AsNoTracking().AnyAsync(
            x => x.ActiveSchedulePlanId == planId,
            cancellationToken);

    public Task<bool> HasActiveSchedulePublishJobAsync(
        Guid planId,
        CancellationToken cancellationToken) =>
        db.SchedulePublishJobs.AsNoTracking().AnyAsync(
            x => x.SchedulePlanId == planId && x.ActiveAcademicTermId != null,
            cancellationToken);

    public async Task<bool> HasActiveScheduleJobAsync(
        Guid planId,
        CancellationToken cancellationToken) =>
        await HasActiveAutomaticScheduleJobAsync(planId, cancellationToken) ||
        await HasActiveSchedulePublishJobAsync(planId, cancellationToken);

    public static ScheduleResult AutomaticScheduleRunningProblem() =>
        ScheduleResult.Conflict(SharedResourceText.Get("Schedules.Plan.AutomaticJobRunning"));

    public static ScheduleResult SchedulePublishRunningProblem() =>
        ScheduleResult.Conflict(SharedResourceText.Get("Schedules.Plan.PublishJobRunning"));

    public static ScheduleResult ScheduleJobRunningProblem() =>
        ScheduleResult.Conflict(SharedResourceText.Get("Schedules.Plan.BackgroundJobRunning"));
}
