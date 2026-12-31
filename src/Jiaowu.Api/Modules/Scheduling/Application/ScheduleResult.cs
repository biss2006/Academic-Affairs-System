
namespace Jiaowu.Api.Modules.Scheduling.Application;

internal enum ScheduleStatus { Found, Created, Updated, Queued, Missing, Invalid, Conflict, Denied }

internal sealed record ScheduleResult(ScheduleStatus Status, object? Value = null, string? Detail = null)
{
    public static ScheduleResult Found(object? value) => new(ScheduleStatus.Found, value);
    public static ScheduleResult Created(Guid id) => new(ScheduleStatus.Created, new { id });
    public static ScheduleResult Updated(object? value = null) => new(ScheduleStatus.Updated, value);
    public static ScheduleResult Queued(object job) => new(ScheduleStatus.Queued, job);
    public static ScheduleResult Missing() => new(ScheduleStatus.Missing);
    public static ScheduleResult Invalid(string detail) => new(ScheduleStatus.Invalid, Detail: detail);
    public static ScheduleResult Conflict(string detail) => new(ScheduleStatus.Conflict, Detail: detail);
}
