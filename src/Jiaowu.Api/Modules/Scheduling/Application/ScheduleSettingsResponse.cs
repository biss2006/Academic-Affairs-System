using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Scheduling.Application;

internal static class ScheduleSettingsResponse
{
    public static object From(ScheduleOptimizationSettings settings) => new
    {
        settings.TeacherSameDayWeight,
        settings.ClassSameDayWeight,
        settings.ClassGapWeight,
        settings.ConsecutiveClassWeight,
        settings.EarlyPeriodPenalty,
        settings.LatePeriodPenalty,
        settings.RoomCapacityWasteWeight,
        settings.CoursePreferenceWeight,
        settings.TeacherGapWeight,
        settings.DailyOverloadWeight,
        settings.CrossCampusTransferWeight,
        settings.LongBreakWeight,
        settings.DailyPeriodTarget,
        settings.ClassConsecutivePeriodTarget,
        settings.CrossCampusTransferMinutes,
        settings.LongBreakMinutes,
        settings.GeneticPopulationSize,
        settings.GeneticGenerationCount,
        settings.GeneticMutationRatePercent
    };
}
