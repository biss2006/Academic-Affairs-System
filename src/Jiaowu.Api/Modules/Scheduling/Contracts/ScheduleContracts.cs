using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Scheduling.Contracts;

public sealed record SchedulePlanRequest(
    Guid AcademicTermId,
    [Required, MaxLength(120)] string Name,
    [Required, MaxLength(30)] string Version,
    [MaxLength(500)] string? Notes);

public sealed record CloneSchedulePlanRequest(
    [Required, MaxLength(120)] string Name,
    [Required, MaxLength(30)] string Version);

public sealed record ScheduleEntryRequest(
    Guid TeachingTaskId,
    Guid? ClassroomId,
    [Range(1, 7)] int DayOfWeek,
    [Range(1, 30)] int StartPeriod,
    [Range(1, 6)] int PeriodCount,
    [Range(1, 30)] int StartWeek,
    [Range(1, 30)] int EndWeek,
    WeekPattern WeekPattern,
    [MaxLength(500)] string? Notes,
    ScheduleEntryKind Kind = ScheduleEntryKind.Lecture);

public sealed record AutomaticScheduleJobResponse(
    Guid Id,
    Guid SchedulePlanId,
    AutomaticScheduleJobStatus Status,
    int TotalTasks,
    int ProcessedTasks,
    int CreatedEntries,
    int CompletedTasks,
    int CurrentGeneration,
    int TotalGenerations,
    IReadOnlyList<string> Messages,
    string? ErrorMessage,
    DateTime CreatedAt,
    DateTime? StartedAt,
    DateTime? CompletedAt);

public sealed record SchedulePublishJobResponse(
    Guid Id,
    Guid SchedulePlanId,
    SchedulePublishJobStatus Status,
    int TotalSteps,
    int CompletedSteps,
    string? CurrentStep,
    string? ErrorMessage,
    DateTime CreatedAt,
    DateTime? StartedAt,
    DateTime? CompletedAt);
