using System;

namespace Jiaowu.Api.Modules.Grades.Application.Commands;

internal enum GradeEntryStatus { Created, Updated, NotFound, Forbidden, Invalid, Conflict }

internal sealed record GradeEntryResult(GradeEntryStatus Status, Guid? Id = null, string? Detail = null)
{
    public static GradeEntryResult NotFound { get; } = new(GradeEntryStatus.NotFound);
    public static GradeEntryResult Forbidden { get; } = new(GradeEntryStatus.Forbidden);
    public static GradeEntryResult Invalid(string detail) => new(GradeEntryStatus.Invalid, Detail: detail);
    public static GradeEntryResult Conflict(string detail) => new(GradeEntryStatus.Conflict, Detail: detail);
}
