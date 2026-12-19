using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Scheduling.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Scheduling.Application.Queries;

internal sealed class SchedulePlanQueries(AppDbContext db, ScheduleJobResponses responses)
{
    public async Task<ScheduleResult> GetPlans(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var source = db.SchedulePlans.AsNoTracking().AsQueryable();
        if (academicTermId.HasValue)
            source = source.Where(x => x.AcademicTermId == academicTermId);
        return ScheduleResult.Found(await source
            .OrderByDescending(x => x.AcademicTerm!.StartDate)
            .ThenByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.Version,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                x.Status,
                x.PublishedAt,
                EntryCount = x.Entries.Count,
                x.UpdatedAt
            })
            .ToListAsync(cancellationToken));
    }

    public async Task<ScheduleResult> GetPlan(Guid id, CancellationToken cancellationToken)
    {
        var plan = await db.SchedulePlans.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.Version,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                x.Status,
                x.Notes,
                x.PublishedAt,
                Entries = x.Entries
                    .OrderBy(entry => entry.DayOfWeek)
                    .ThenBy(entry => entry.StartPeriod)
                    .ThenBy(entry => entry.Id)
                    .Select(entry => new
                    {
                        entry.Id,
                        entry.TeachingTaskId,
                        entry.Kind,
                        TaskNumber = entry.TeachingTask!.TaskNumber,
                        TaskName = entry.TeachingTask.Name,
                        CourseCode = entry.TeachingTask.Course!.Code,
                        CourseName = entry.TeachingTask.Course.Name,
                        TeacherNames = entry.TeachingTask.Teachers
                            .OrderByDescending(item => item.IsPrimary)
                            .Select(item => item.Teacher!.Name),
                        ClassNames = entry.TeachingTask.Classes
                            .Select(item => item.AdministrativeClass!.Name),
                        entry.ClassroomId,
                        ClassroomName = entry.Classroom == null
                            ? null
                            : entry.Classroom.Name,
                        BuildingName = entry.Classroom == null
                            ? null
                            : entry.Classroom.Building!.Name,
                        CampusName = entry.Classroom == null
                            ? null
                            : entry.Classroom.Building!.Campus!.Name,
                        entry.DayOfWeek,
                        entry.StartPeriod,
                        entry.PeriodCount,
                        entry.StartWeek,
                        entry.EndWeek,
                        entry.WeekPattern,
                        entry.Notes
                    })
            })
            .FirstOrDefaultAsync(cancellationToken);
        return plan is null ? ScheduleResult.Missing() : ScheduleResult.Found(plan);
    }

    public async Task<ScheduleResult> Preflight(Guid planId, CancellationToken cancellationToken)
    {
        var termId = await db.SchedulePlans.AsNoTracking()
            .Where(x => x.Id == planId && x.Status == SchedulePlanStatus.Draft)
            .Select(x => (Guid?)x.AcademicTermId).SingleOrDefaultAsync(cancellationToken);
        if (!termId.HasValue) return ScheduleResult.Missing();

        var tasks = db.TeachingTasks.AsNoTracking()
            .Where(x => x.AcademicTermId == termId.Value &&
                        x.Status == TeachingTaskStatus.Published &&
                        x.SchedulingMode == TeachingTaskSchedulingMode.Standard);
        var scheduled = db.ScheduleEntries.Where(x => x.SchedulePlanId == planId)
            .Select(x => x.TeachingTaskId).Distinct();
        var missing = tasks.Where(x => !scheduled.Contains(x.Id));
        const int maxExamples = 20;
        var examples = await missing.OrderBy(x => x.TaskNumber).ThenBy(x => x.Id)
            .Take(maxExamples).Select(x => new { x.Name, CourseName = x.Course!.Name }).ToListAsync(cancellationToken);
        return ScheduleResult.Found(new
        {
            totalTasks = await tasks.CountAsync(cancellationToken),
            scheduledTasks = await scheduled.CountAsync(cancellationToken),
            unscheduledTasks = examples.Count < maxExamples ? examples.Count : await missing.CountAsync(cancellationToken),
            messages = examples.Select(x => SharedResourceText.Get("Schedules.Job.MissingTask", x.CourseName, x.Name)).ToArray()
        });
    }

    public async Task<ScheduleResult> GetAutomaticScheduleJob(
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var job = await db.AutomaticScheduleJobs.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == jobId, cancellationToken);
        return job is null ? ScheduleResult.Missing() : ScheduleResult.Found(responses.ToResponse(job));
    }

    public async Task<ScheduleResult> GetLatestAutomaticScheduleJob(
        Guid planId,
        CancellationToken cancellationToken)
    {
        var job = await db.AutomaticScheduleJobs.AsNoTracking()
            .Where(x => x.SchedulePlanId == planId)
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return ScheduleResult.Found(job is null ? null : responses.ToResponse(job));
    }

    public async Task<ScheduleResult> GetSchedulePublishJob(
        Guid jobId,
        CancellationToken cancellationToken)
    {
        var job = await db.SchedulePublishJobs.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == jobId, cancellationToken);
        return job is null ? ScheduleResult.Missing() : ScheduleResult.Found(responses.ToResponse(job));
    }

    public async Task<ScheduleResult> GetLatestSchedulePublishJob(
        Guid planId,
        CancellationToken cancellationToken)
    {
        var job = await db.SchedulePublishJobs.AsNoTracking()
            .Where(x => x.SchedulePlanId == planId)
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return ScheduleResult.Found(job is null ? null : responses.ToResponse(job));
    }
}
