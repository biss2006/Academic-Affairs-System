using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Scheduling;

namespace Jiaowu.Api.Infrastructure.CourseSelection;

public static class CourseSelectionRules
{
    public static bool IsSelectionOpen(CourseSelectionRound round, DateTime nowUtc) =>
        round.Status == CourseSelectionRoundStatus.Open &&
        nowUtc >= round.StartsAt &&
        nowUtc <= round.EndsAt;

    public static bool CanWithdraw(CourseSelectionRound round, DateTime nowUtc) =>
        round.Status == CourseSelectionRoundStatus.Open &&
        nowUtc <= round.WithdrawalEndsAt;

    public static bool SupportsProxyEnrollment(CourseNature nature) =>
        nature == CourseNature.GeneralRequired;

    public static bool RequiresPublishedSchedule(TeachingTaskSchedulingMode schedulingMode) =>
        schedulingMode == TeachingTaskSchedulingMode.Standard;

    public static bool HasScheduleConflict(
        IEnumerable<ScheduleEntry> candidateEntries,
        IEnumerable<ScheduleEntry> selectedEntries) =>
        candidateEntries.Any(candidate =>
            selectedEntries.Any(selected =>
                ScheduleConflictDetector.TimeOverlaps(candidate, selected)));
}
