using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Graduation.Contracts;

public sealed record GraduationClearanceBatchRequest(
    [Required, MinLength(3), MaxLength(120)] string Name,
    [Range(2000, 2200)] int GraduationYear,
    [MaxLength(500)] string? Notes,
    IReadOnlyList<GraduationClearanceItemRequest> Items);

public sealed record GraduationClearanceStudentCursor(string StudentNumber, Guid Id);

public sealed record GraduationClearanceItemRequest(
    [Required, MinLength(2), MaxLength(30)] string Code,
    [Required, MinLength(2), MaxLength(100)] string Name,
    [Required, MinLength(2), MaxLength(100)] string ResponsibleUnit,
    [Required, MaxLength(30)] string ResponsibleRole,
    bool IsRequired);

public sealed record GraduationClearanceRecordRequest(
    GraduationClearanceRecordStatus Status,
    [MaxLength(500)] string? Notes);
