using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Scheduling.Contracts;

public sealed record ScheduleTimeSlotRequest(
    [Range(1, 30)] int PeriodNumber,
    [Required, MaxLength(40)] string Name,
    TimeOnly StartsAt,
    TimeOnly EndsAt,
    bool IsEnabled);

public sealed record ScheduleOptimizationSettingsRequest(
    [Range(0, 10_000)] int TeacherSameDayWeight,
    [Range(0, 10_000)] int ClassSameDayWeight,
    [Range(0, 10_000)] int ClassGapWeight,
    [Range(0, 10_000)] int ConsecutiveClassWeight,
    [Range(0, 10_000)] int EarlyPeriodPenalty,
    [Range(0, 10_000)] int LatePeriodPenalty,
    [Range(0, 10_000)] int RoomCapacityWasteWeight,
    [Range(0, 10_000)] int CoursePreferenceWeight = 180,
    [Range(12, 64)] int GeneticPopulationSize = 32,
    [Range(12, 160)] int GeneticGenerationCount = 80,
    [Range(1, 50)] int GeneticMutationRatePercent = 12,
    [Range(0, 10_000)] int TeacherGapWeight = ScheduleOptimizationSettings.DefaultTeacherGapWeight,
    [Range(0, 10_000)] int DailyOverloadWeight = ScheduleOptimizationSettings.DefaultDailyOverloadWeight,
    [Range(0, 10_000)] int CrossCampusTransferWeight = ScheduleOptimizationSettings.DefaultCrossCampusTransferWeight,
    [Range(0, 10_000)] int LongBreakWeight = ScheduleOptimizationSettings.DefaultLongBreakWeight,
    [Range(2, 30)] int? DailyPeriodTarget = null,
    [Range(2, 30)] int? ClassConsecutivePeriodTarget = null,
    [Range(1, 1440)] int? CrossCampusTransferMinutes = null,
    [Range(1, 1440)] int? LongBreakMinutes = null);

public sealed record TeachingTaskScheduleConstraintRequest(
    TeachingTaskSchedulingMode SchedulingMode,
    bool RequiresClassroom,
    Guid? RequiredCampusId,
    Guid? RequiredBuildingId,
    IReadOnlyList<Guid> AllowedClassroomIds,
    IReadOnlyList<int> AllowedDayOfWeeks,
    [Range(1, 30)] int? EarliestPeriod,
    [Range(1, 30)] int? LatestPeriod,
    TeachingVenueNature AllowedExperimentVenueNatures = 0,
    IReadOnlyList<Guid>? AllowedExperimentClassroomIds = null,
    Guid? ExperimentRequiredCampusId = null,
    Guid? ExperimentRequiredBuildingId = null,
    IReadOnlyList<int>? PreferredDayOfWeeks = null,
    [Range(1, 30)] int? PreferredEarliestPeriod = null,
    [Range(1, 30)] int? PreferredLatestPeriod = null);

public sealed record TeachingTaskScheduleConstraintBatchRequest(
    Guid AcademicTermId,
    [MinLength(1), MaxLength(500)] IReadOnlyCollection<Guid> TeachingTaskIds,
    TeachingTaskSchedulingMode? SchedulingMode,
    bool? RequiresClassroom,
    IReadOnlyList<int>? AllowedDayOfWeeks,
    bool UpdateClassroomScope,
    Guid? RequiredCampusId,
    Guid? RequiredBuildingId,
    IReadOnlyList<Guid>? AllowedClassroomIds,
    bool UpdatePeriodRange,
    [Range(1, 30)] int? EarliestPeriod,
    [Range(1, 30)] int? LatestPeriod,
    bool UpdateExperimentClassroomScope = false,
    TeachingVenueNature? AllowedExperimentVenueNatures = null,
    IReadOnlyList<Guid>? AllowedExperimentClassroomIds = null,
    Guid? ExperimentRequiredCampusId = null,
    Guid? ExperimentRequiredBuildingId = null);
