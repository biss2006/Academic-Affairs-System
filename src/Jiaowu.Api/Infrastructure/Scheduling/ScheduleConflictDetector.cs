using Jiaowu.Api.Modules.Scheduling.Domain;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;

namespace Jiaowu.Api.Infrastructure.Scheduling;

public static class ScheduleConflictDetector
{
    public static string? FindConflict(IReadOnlyList<ScheduleEntry> entries) =>
        ScheduleConflictRules.FindConflict(entries) is { } conflict
            ? SharedResourceText.GetDefault("Schedules.Job.Conflict",
                conflict.First, conflict.Second, SharedResourceText.GetDefault(conflict.Reason))
            : null;

    public static bool TimeOverlaps(ScheduleEntry first, ScheduleEntry second) =>
        ScheduleConflictRules.TimeOverlaps(first, second);

    public static string? ConflictReasonKey(ScheduleEntry first, ScheduleEntry second) =>
        ScheduleConflictRules.ConflictReasonKey(first, second);
}
