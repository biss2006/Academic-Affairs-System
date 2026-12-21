using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Modules.Examinations.Contracts;

public sealed record ExamPlanRequest(
    Guid AcademicTermId,
    [Required, MaxLength(120)] string Name,
    [MaxLength(500)] string? Notes);
