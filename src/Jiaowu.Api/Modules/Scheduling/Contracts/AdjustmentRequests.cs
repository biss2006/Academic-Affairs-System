using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Scheduling.Contracts;

public sealed record CourseAdjustmentRequest(
    Guid TeachingTaskId,
    CourseAdjustmentType Type,
    [Required, MaxLength(500)] string Reason,
    bool Submit,
    DateOnly? TargetDate,
    [Range(1, 7)] int? DayOfWeek,
    [Range(1, 30)] int? StartPeriod,
    [Range(1, 6)] int? PeriodCount,
    Guid? ClassroomId,
    Guid? SubstituteTeacherId,
    int? CancelWeek,
    DateOnly? CancelDate,
    Guid? SourceScheduleEntryId = null,
    int? SourceWeek = null);

public sealed record RejectionRequest(
    [MaxLength(500)] string? Comment);
