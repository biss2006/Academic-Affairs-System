namespace Jiaowu.Api.Modules.StudentDisciplines.Application;

internal enum DisciplineStatus { Found, Saved, Missing, Invalid, Conflict }

internal sealed record DisciplineResult(DisciplineStatus Status, object? Value = null)
{
    public static DisciplineResult Found(object value) => new(DisciplineStatus.Found, value);
    public static DisciplineResult Saved() => new(DisciplineStatus.Saved);
    public static DisciplineResult Missing() => new(DisciplineStatus.Missing);
    public static DisciplineResult Invalid(string? message = null) => new(DisciplineStatus.Invalid, message);
    public static DisciplineResult Conflict(string message) => new(DisciplineStatus.Conflict, message);
}
