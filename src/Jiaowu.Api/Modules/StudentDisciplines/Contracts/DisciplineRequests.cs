using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.StudentDisciplines.Contracts;

public sealed record DisciplineInput(
    Guid StudentId,
    [Required, StringLength(100, MinimumLength = 1)] string DisciplineType,
    [Required, StringLength(4000, MinimumLength = 1)] string Facts,
    [Required, StringLength(2000, MinimumLength = 1)] string Basis,
    [Required, StringLength(200, MinimumLength = 1)] string DecisionNumber,
    [Required, StringLength(200, MinimumLength = 1)] string DecisionAuthority,
    DateOnly DecisionDate, DateOnly EffectiveDate);
public sealed record TransitionInput(StudentDisciplineState State, [StringLength(1000)] string? Comment);
