using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Modules.Teaching.Contracts;

public sealed record CourseEquivalencyRuleRequest(Guid OriginalCourseId, Guid SubstituteCourseId, Guid? MajorId, int? EffectiveGrade, bool IsEnabled, [MaxLength(500)] string? Notes);
