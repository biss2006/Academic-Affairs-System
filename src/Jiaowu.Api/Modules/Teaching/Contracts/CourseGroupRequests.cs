using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Modules.Teaching.Contracts;

public sealed record CourseGroupRequest(
    [Required, MaxLength(30)] string Code,
    [Required, MaxLength(100)] string Name,
    [MaxLength(500)] string? Description);

public sealed record CourseGroupCourseRequest(
    Guid CourseId,
    [Range(1, 20)] int RecommendedSemester = 1);

public sealed record CourseGroupCourseSemesterRequest(
    [Range(1, 20)] int RecommendedSemester);
