using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Scheduling.Contracts;

public sealed record MoodleCourseLinkRequest(string? Url);
public sealed record MoodleCourseBatchRequest(Guid AcademicTermId, Guid CourseId, string? Url);

public sealed record TeachingTaskRequest(
    [Required, MaxLength(40)] string TaskNumber,
    [Required, MaxLength(120)] string Name,
    Guid AcademicTermId,
    Guid CourseId,
    [Range(1, 10000)] int Capacity,
    [Range(1, 30)] int StartWeek,
    [Range(1, 30)] int EndWeek,
     [Range(1, 40)] int WeeklyHours,
     IReadOnlyCollection<Guid> TeacherIds,
     Guid? PrimaryTeacherId,
     IReadOnlyCollection<Guid> ClassIds,
     [MaxLength(500)] string? Notes,
     TeachingTaskSchedulingMode SchedulingMode = TeachingTaskSchedulingMode.Standard);

public sealed record PublicCourseTaskGenerationRequest(
    Guid AcademicTermId,
    Guid CourseId,
    [Range(1, 10)] int ClassesPerTask,
    [Range(1, 30)] int StartWeek,
    [Range(1, 30)] int EndWeek,
    [Range(1, 40)] int WeeklyHours,
    IReadOnlyCollection<Guid> ClassIds);

public sealed record TeachingTaskBatchRequest(
    TeachingTaskBatchOperation Operation,
    [MinLength(1), MaxLength(100)] IReadOnlyCollection<Guid> Ids);

public enum TeachingTaskBatchOperation
{
    Publish = 1,
    Delete = 2,
    Archive = 3,
    Unarchive = 4
}
