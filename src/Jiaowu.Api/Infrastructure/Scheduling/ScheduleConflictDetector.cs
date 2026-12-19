using Jiaowu.Api.Modules.Scheduling.Domain;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Infrastructure.Scheduling;

public static class ScheduleConflictDetector
{
    public static string? FindConflict(IReadOnlyList<ScheduleEntry> entries)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            for (var j = i + 1; j < entries.Count; j++)
            {
                var first = entries[i];
                var second = entries[j];
                if (!TimeOverlaps(first, second)) continue;
                var reason = ConflictReasonKey(first, second);
                if (reason is not null)
                    return SharedResourceText.GetDefault("Schedules.Job.Conflict",
                        first.TeachingTask!.Name, second.TeachingTask!.Name, SharedResourceText.GetDefault(reason));
            }
        }
        return null;
    }

    public static bool TimeOverlaps(ScheduleEntry first, ScheduleEntry second) =>
        ScheduleConflictRules.TimeOverlaps(first, second);

    public static string? ConflictReasonKey(ScheduleEntry first, ScheduleEntry second) =>
        ScheduleConflictRules.ConflictReasonKey(first, second);
}
