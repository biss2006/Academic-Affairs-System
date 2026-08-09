using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Timetables;

public sealed class PublishedTimetableProjectionService(AppDbContext db)
{
    public async Task RebuildPublishedPlansForTaskAsync(Guid teachingTaskId, CancellationToken cancellationToken)
    {
        var plans = await db.SchedulePlans
            .Where(plan => plan.Status == SchedulePlanStatus.Published &&
                plan.Entries.Any(entry => entry.TeachingTaskId == teachingTaskId))
            .Include(plan => plan.Entries)
            .ToListAsync(cancellationToken);
        foreach (var plan in plans)
            await RebuildAsync(plan, cancellationToken);
    }

    public async Task RebuildAsync(SchedulePlan plan, CancellationToken cancellationToken)
    {
        var previous = db.PublishedScheduleOccurrences.Where(x => x.SchedulePlanId == plan.Id);
        db.PublishedScheduleOccurrences.RemoveRange(previous);

        var rows = new List<PublishedScheduleOccurrence>();
        foreach (var entry in plan.Entries)
        for (var week = entry.StartWeek; week <= entry.EndWeek; week++)
        {
            if (entry.WeekPattern == WeekPattern.Odd && week % 2 == 0 ||
                entry.WeekPattern == WeekPattern.Even && week % 2 != 0) continue;
            rows.Add(new PublishedScheduleOccurrence
            {
                SchedulePlanId = plan.Id,
                AcademicTermId = plan.AcademicTermId,
                ScheduleEntryId = entry.Id,
                TeachingTaskId = entry.TeachingTaskId,
                ClassroomId = entry.ClassroomId,
                Week = week,
                DayOfWeek = entry.DayOfWeek,
                StartPeriod = entry.StartPeriod,
                PeriodCount = entry.PeriodCount,
                Kind = entry.Kind
            });
        }
        db.PublishedScheduleOccurrences.AddRange(rows);
        await db.SaveChangesAsync(cancellationToken);
    }
}
