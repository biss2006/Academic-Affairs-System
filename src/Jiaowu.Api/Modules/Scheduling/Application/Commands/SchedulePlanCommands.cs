using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Scheduling.Contracts;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Scheduling.Application.Commands.ScheduleDrafts;
using static Jiaowu.Api.Modules.Scheduling.Domain.ScheduleRules;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

internal sealed class SchedulePlanCommands(AppDbContext db)
{
    private readonly ScheduleDrafts drafts = new(db);

    public Task<ScheduleResult> CreatePlan(
        SchedulePlanRequest request,
        CancellationToken cancellationToken) =>
        ScheduleTransaction.ExecuteAsync(db, () => CreatePlanCore(request, cancellationToken), cancellationToken);

    private async Task<ScheduleResult> CreatePlanCore(
        SchedulePlanRequest request,
        CancellationToken cancellationToken)
    {
        if (!await db.AcademicTerms.AnyAsync(
                x => x.Id == request.AcademicTermId && x.IsEnabled,
                cancellationToken))
            return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Term.Unavailable"));
        var plan = new SchedulePlan
        {
            AcademicTermId = request.AcademicTermId,
            Name = request.Name.Trim(),
            Version = request.Version.Trim(),
            Notes = Normalize(request.Notes)
        };
        db.SchedulePlans.Add(plan);
        return ScheduleResult.Created(plan.Id);
    }

    public Task<ScheduleResult> UpdatePlan(
        Guid id,
        SchedulePlanRequest request,
        CancellationToken cancellationToken) =>
        ScheduleTransaction.ExecuteAsync(db, () => UpdatePlanCore(id, request, cancellationToken), cancellationToken);

    private async Task<ScheduleResult> UpdatePlanCore(
        Guid id,
        SchedulePlanRequest request,
        CancellationToken cancellationToken)
    {
        var plan = await db.SchedulePlans.FindAsync([id], cancellationToken);
        if (plan is null) return ScheduleResult.Missing();
        if (await drafts.HasActiveScheduleJobAsync(id, cancellationToken))
            return ScheduleJobRunningProblem();
        if (plan.Status != SchedulePlanStatus.Draft)
            return ScheduleResult.Conflict(SharedResourceText.Get("Schedules.Plan.NotEditable"));
        if (!await db.AcademicTerms.AnyAsync(
                x => x.Id == request.AcademicTermId && x.IsEnabled,
                cancellationToken))
            return ScheduleResult.Invalid(SharedResourceText.Get("Schedules.Term.Unavailable"));
        plan.AcademicTermId = request.AcademicTermId;
        plan.Name = request.Name.Trim();
        plan.Version = request.Version.Trim();
        plan.Notes = Normalize(request.Notes);
        return ScheduleResult.Updated();
    }

    public Task<ScheduleResult> ClonePlan(
        Guid id,
        CloneSchedulePlanRequest request,
        CancellationToken cancellationToken) =>
        ScheduleTransaction.ExecuteAsync(db, () => ClonePlanCore(id, request, cancellationToken), cancellationToken);

    private async Task<ScheduleResult> ClonePlanCore(
        Guid id,
        CloneSchedulePlanRequest request,
        CancellationToken cancellationToken)
    {
        if (await drafts.HasActiveScheduleJobAsync(id, cancellationToken))
            return ScheduleJobRunningProblem();
        var source = await db.SchedulePlans.AsNoTracking()
            .Include(x => x.Entries)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (source is null) return ScheduleResult.Missing();
        var copy = new SchedulePlan
        {
            AcademicTermId = source.AcademicTermId,
            Name = request.Name.Trim(),
            Version = request.Version.Trim(),
            Notes = source.Notes,
            Entries = source.Entries.Select(entry => new ScheduleEntry
            {
                TeachingTaskId = entry.TeachingTaskId,
                Kind = entry.Kind,
                ClassroomId = entry.ClassroomId,
                DayOfWeek = entry.DayOfWeek,
                StartPeriod = entry.StartPeriod,
                PeriodCount = entry.PeriodCount,
                StartWeek = entry.StartWeek,
                EndWeek = entry.EndWeek,
                WeekPattern = entry.WeekPattern,
                Notes = entry.Notes
            }).ToList()
        };
        db.SchedulePlans.Add(copy);
        return ScheduleResult.Created(copy.Id);
    }

    public Task<ScheduleResult> DeletePlan(Guid id, CancellationToken cancellationToken) =>
        ScheduleTransaction.ExecuteAsync(db, () => DeletePlanCore(id, cancellationToken), cancellationToken);

    private async Task<ScheduleResult> DeletePlanCore(Guid id, CancellationToken cancellationToken)
    {
        var plan = await db.SchedulePlans.FindAsync([id], cancellationToken);
        if (plan is null) return ScheduleResult.Missing();
        if (await drafts.HasActiveScheduleJobAsync(id, cancellationToken))
            return ScheduleJobRunningProblem();
        if (plan.Status != SchedulePlanStatus.Draft)
            return ScheduleResult.Conflict(SharedResourceText.Get("Schedules.Plan.DeleteDraftOnly"));
        db.SchedulePlans.Remove(plan);
        return ScheduleResult.Updated();
    }
}
