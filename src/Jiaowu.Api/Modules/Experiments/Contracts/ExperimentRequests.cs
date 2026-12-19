using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Experiments.Contracts;

public sealed record ExperimentProjectRequest(
    Guid TeachingTaskId,
    [Required, MaxLength(40)] string Code,
    [Required, MaxLength(120)] string Name,
    ExperimentArrangementMode ArrangementMode,
    [MaxLength(1000)] string? Description,
    [MaxLength(1000)] string? Requirements,
    DateOnly StartDate,
    DateOnly EndDate,
    Guid? ScheduleEntryId = null,
    DateTime? SelectionStartsAt = null,
    DateTime? SelectionEndsAt = null);

public sealed record PublishedExperimentProjectCorrectionRequest(
    [Required, MaxLength(120)] string Name,
    [MaxLength(1000)] string? Description,
    [MaxLength(1000)] string? Requirements);

public sealed record ExperimentProjectBatchRequest(
    [Required] IReadOnlyList<Guid> TeachingTaskIds,
    [Required, MaxLength(40)] string Code,
    [Required, MaxLength(120)] string Name,
    ExperimentArrangementMode ArrangementMode,
    [MaxLength(1000)] string? Description,
    [MaxLength(1000)] string? Requirements,
    DateOnly StartDate,
    DateOnly EndDate,
    IReadOnlyList<string>? Names = null,
    bool GenerateSequentialNames = false,
    DateTime? SelectionStartsAt = null,
    DateTime? SelectionEndsAt = null,
    [Range(1, 100)] int ProjectCount = 1)
{
    public ExperimentProjectRequest ForTeachingTask(Guid teachingTaskId) =>
        new(
            teachingTaskId,
            Code,
            Name,
            ArrangementMode,
            Description,
            Requirements,
            StartDate,
            EndDate,
            null,
            SelectionStartsAt,
            SelectionEndsAt);
}

public sealed record ExperimentProjectBulkRequest(
    [Required] IReadOnlyList<Guid> ProjectIds);

public sealed record ExperimentProjectBatchNamesRequest(
    [Required] IReadOnlyList<Guid> ProjectIds,
    [Required] IReadOnlyList<string> Names);

public sealed record ExperimentSessionRequest(
    Guid ClassroomId,
    DateOnly SessionDate,
    [Range(1, 30)] int StartPeriod,
    [Range(1, 30)] int PeriodCount,
    [Range(1, 10000)] int Capacity,
    [MaxLength(500)] string? Notes,
    [Required, MinLength(1)] IReadOnlyList<Guid>? InstructorTeacherIds = null);

public sealed record ProxyExperimentBookingRequest(Guid StudentId);

public sealed record ProxyExperimentBookingBatchRequest(
    [Required, MinLength(1)] IReadOnlyCollection<Guid> StudentIds);

public sealed record ExperimentSessionBatchRequest(
    [Required] IReadOnlyList<ExperimentSessionBatchItem> Items);

public sealed record ExperimentSessionBatchItem(
    Guid ProjectId,
    Guid ClassroomId,
    DateOnly SessionDate,
    [Range(1, 30)] int StartPeriod,
    [Range(1, 30)] int PeriodCount,
    [Range(1, 10000)] int Capacity,
    [MaxLength(500)] string? Notes,
    [Required, MinLength(1)] IReadOnlyList<Guid>? InstructorTeacherIds = null)
{
    public ExperimentSessionRequest ToSessionRequest() =>
        new(
            ClassroomId,
            SessionDate,
            StartPeriod,
            PeriodCount,
            Capacity,
            Notes,
            InstructorTeacherIds);
}

public sealed record ExperimentPeriodOption(
    Guid AcademicTermId,
    int PeriodNumber,
    string Name,
    string StartsAt,
    string EndsAt);
