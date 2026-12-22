using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Graduation.Contracts;

public sealed record GraduationAuditBatchRequest(
    [Required, MinLength(3), MaxLength(120)] string Name,
    [Range(2000, 2200)] int GraduationYear,
    [Range(2000, 2200)] int EnrollmentYear,
    [MaxLength(500)] string? Notes);

public sealed record GraduationAuditDecisionRequest(
    GraduationAuditConclusion Conclusion,
    [Required, MinLength(5), MaxLength(500)] string Comment);
