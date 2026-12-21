namespace Jiaowu.Api.Modules.Examinations.Application;

internal enum ExamStatus { Found, Queued, Created, Updated, Forbidden, Missing, Invalid, Conflict }

internal sealed record ExamResult(ExamStatus Status, object? Value = null, string Detail = "")
{
    public static ExamResult Found(object value) => new(ExamStatus.Found, value);
    public static ExamResult Created(Guid id) => new(ExamStatus.Created, new { id });
    public static ExamResult Updated(object? value = null) => new(ExamStatus.Updated, value);
    public static ExamResult Missing() => new(ExamStatus.Missing);
    public static ExamResult Invalid(string detail) => new(ExamStatus.Invalid, Detail: detail);
    public static ExamResult Conflict(string detail) => new(ExamStatus.Conflict, Detail: detail);
}
