using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.BaseData.Contracts;

public sealed record CourseRequest(
    [Required, MaxLength(40)] string Code,
    [Required, MaxLength(100)] string Name,
    [MaxLength(150)] string? EnglishName,
    Guid CollegeId,
    Guid CourseCategoryId,
    [Range(typeof(decimal), "0.1", "99")] decimal Credits,
    [Range(1, 1000)] int TotalHours,
    [Range(0, 1000)] int LectureHours,
    [Range(0, 1000)] int PracticeHours,
    CourseNature Nature,
    AssessmentMethod AssessmentMethod,
    [MaxLength(1000)] string? Description,
    bool IsEnabled,
    int SortOrder,
    IReadOnlyCollection<Guid>? PrerequisiteCourseIds = null,
    GradeEvaluationMethod GradeEvaluationMethod = GradeEvaluationMethod.Percentage);
