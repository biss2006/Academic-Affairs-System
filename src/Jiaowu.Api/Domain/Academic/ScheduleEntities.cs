using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.Academic;

public sealed class SchedulePlan : EntityBase
{
    public Guid AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }
    public required string Name { get; set; }
    public required string Version { get; set; }
    public SchedulePlanStatus Status { get; set; } = SchedulePlanStatus.Draft;
    public string? Notes { get; set; }
    public DateTime? PublishedAt { get; set; }
    public ICollection<ScheduleEntry> Entries { get; set; } = [];
}

public sealed class ScheduleEntry : EntityBase
{
    public Guid SchedulePlanId { get; set; }
    public SchedulePlan? SchedulePlan { get; set; }
    public Guid TeachingTaskId { get; set; }
    public TeachingTask? TeachingTask { get; set; }
    public ScheduleEntryKind Kind { get; set; } = ScheduleEntryKind.Lecture;
    public Guid? ClassroomId { get; set; }
    public Classroom? Classroom { get; set; }
    public int DayOfWeek { get; set; }
    public int StartPeriod { get; set; }
    public int PeriodCount { get; set; }
    public int StartWeek { get; set; }
    public int EndWeek { get; set; }
    public WeekPattern WeekPattern { get; set; }
    public string? Notes { get; set; }
}

public sealed class ScheduleTimeSlot : EntityBase
{
    public Guid AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }
    public int PeriodNumber { get; set; }
    public required string Name { get; set; }
    public TimeOnly StartsAt { get; set; }
    public TimeOnly EndsAt { get; set; }
    public bool IsEnabled { get; set; } = true;
}

/// <summary>
/// 学期级自动排课的软约束权重。所有值为 0 时表示关闭对应偏好；
/// 硬约束（冲突、容量和课程可用范围）始终优先于这些设置。
/// </summary>
public sealed class ScheduleOptimizationSettings : EntityBase
{
    public const int DefaultTeacherGapWeight = 90;
    public const int DefaultDailyOverloadWeight = 180;
    public const int DefaultCrossCampusTransferWeight = 400;
    public const int DefaultLongBreakWeight = 350;
    public const int DefaultDailyPeriodTarget = 6;
    public const int DefaultClassConsecutivePeriodTarget = 4;
    public const int DefaultCrossCampusTransferMinutes = 30;
    public const int DefaultLongBreakMinutes = 60;

    public Guid AcademicTermId { get; set; }
    public AcademicTerm? AcademicTerm { get; set; }
    public int TeacherSameDayWeight { get; set; } = 120;
    public int ClassSameDayWeight { get; set; } = 100;
    public int ClassGapWeight { get; set; } = 240;
    public int ConsecutiveClassWeight { get; set; } = 60;
    public int EarlyPeriodPenalty { get; set; } = 30;
    public int LatePeriodPenalty { get; set; } = 30;
    public int RoomCapacityWasteWeight { get; set; } = 1;
    public int CoursePreferenceWeight { get; set; } = 180;
    public int TeacherGapWeight { get; set; } = DefaultTeacherGapWeight;
    public int DailyOverloadWeight { get; set; } = DefaultDailyOverloadWeight;
    public int CrossCampusTransferWeight { get; set; } = DefaultCrossCampusTransferWeight;
    public int LongBreakWeight { get; set; } = DefaultLongBreakWeight;
    public int DailyPeriodTarget { get; set; } = DefaultDailyPeriodTarget;
    public int ClassConsecutivePeriodTarget { get; set; } = DefaultClassConsecutivePeriodTarget;
    public int CrossCampusTransferMinutes { get; set; } = DefaultCrossCampusTransferMinutes;
    public int LongBreakMinutes { get; set; } = DefaultLongBreakMinutes;
    public int GeneticPopulationSize { get; set; } = 32;
    public int GeneticGenerationCount { get; set; } = 80;
    public int GeneticMutationRatePercent { get; set; } = 12;

    public static ScheduleOptimizationSettings CreateDefault(Guid academicTermId) =>
        new() { AcademicTermId = academicTermId };
}

public sealed class TeachingTaskScheduleConstraint : EntityBase
{
    public Guid TeachingTaskId { get; set; }
    public TeachingTask? TeachingTask { get; set; }
    public bool RequiresClassroom { get; set; } = true;
    public Guid? RequiredCampusId { get; set; }
    public Campus? RequiredCampus { get; set; }
    public Guid? RequiredBuildingId { get; set; }
    public Building? RequiredBuilding { get; set; }
    public Guid? ExperimentRequiredCampusId { get; set; }
    public Campus? ExperimentRequiredCampus { get; set; }
    public Guid? ExperimentRequiredBuildingId { get; set; }
    public Building? ExperimentRequiredBuilding { get; set; }
    public string? AllowedDayOfWeeks { get; set; }
    public int? EarliestPeriod { get; set; }
    public int? LatestPeriod { get; set; }
    public string? PreferredDayOfWeeks { get; set; }
    public int? PreferredEarliestPeriod { get; set; }
    public int? PreferredLatestPeriod { get; set; }
    public TeachingVenueNature AllowedExperimentVenueNatures { get; set; }
    public ICollection<TeachingTaskAllowedClassroom> AllowedClassrooms { get; set; } = [];
    public ICollection<TeachingTaskAllowedExperimentClassroom> AllowedExperimentClassrooms { get; set; } = [];
}

public sealed class TeachingTaskAllowedClassroom
{
    public Guid TeachingTaskScheduleConstraintId { get; set; }
    public TeachingTaskScheduleConstraint? TeachingTaskScheduleConstraint { get; set; }
    public Guid ClassroomId { get; set; }
    public Classroom? Classroom { get; set; }
}

public sealed class PublishedScheduleOccurrence : EntityBase
{
    public Guid SchedulePlanId { get; set; }
    public Guid AcademicTermId { get; set; }
    public Guid ScheduleEntryId { get; set; }
    public Guid TeachingTaskId { get; set; }
    public Guid? ClassroomId { get; set; }
    public int Week { get; set; }
    public int DayOfWeek { get; set; }
    public int StartPeriod { get; set; }
    public int PeriodCount { get; set; }
    public ScheduleEntryKind Kind { get; set; }
    public ScheduleEntry? ScheduleEntry { get; set; }
    public TeachingTask? TeachingTask { get; set; }
    public Classroom? Classroom { get; set; }
}

public sealed class TeachingTaskAllowedExperimentClassroom
{
    public Guid TeachingTaskScheduleConstraintId { get; set; }
    public TeachingTaskScheduleConstraint? TeachingTaskScheduleConstraint { get; set; }
    public Guid ClassroomId { get; set; }
    public Classroom? Classroom { get; set; }
}

public sealed class AutomaticScheduleJob : EntityBase
{
    public Guid SchedulePlanId { get; set; }
    public SchedulePlan? SchedulePlan { get; set; }
    public Guid? ActiveSchedulePlanId { get; set; }
    public Guid? RequestedByUserId { get; set; }
    public AutomaticScheduleJobStatus Status { get; set; } =
        AutomaticScheduleJobStatus.Queued;
    public int TotalTasks { get; set; }
    public int ProcessedTasks { get; set; }
    public int CreatedEntries { get; set; }
    public int CompletedTasks { get; set; }
    public int CurrentGeneration { get; set; }
    public int TotalGenerations { get; set; }
    public string? MessagesJson { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public sealed class SchedulePublishJob : EntityBase
{
    public Guid SchedulePlanId { get; set; }
    public SchedulePlan? SchedulePlan { get; set; }
    public Guid AcademicTermId { get; set; }
    public Guid? ActiveAcademicTermId { get; set; }
    public Guid? RequestedByUserId { get; set; }
    public SchedulePublishJobStatus Status { get; set; } =
        SchedulePublishJobStatus.Queued;
    public int TotalSteps { get; set; } = 5;
    public int CompletedSteps { get; set; }
    public string? CurrentStep { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public enum SchedulePlanStatus
{
    Draft = 1,
    Published = 2,
    Archived = 3
}

public enum AutomaticScheduleJobStatus
{
    Queued = 1,
    Running = 2,
    Succeeded = 3,
    Failed = 4
}

public enum SchedulePublishJobStatus
{
    Queued = 1,
    Running = 2,
    Succeeded = 3,
    Failed = 4
}

public enum WeekPattern
{
    All = 1,
    Odd = 2,
    Even = 3
}

public enum ScheduleEntryKind
{
    Lecture = 1,
    Experiment = 2
}
