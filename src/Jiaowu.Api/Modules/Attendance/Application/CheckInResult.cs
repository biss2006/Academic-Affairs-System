namespace Jiaowu.Api.Modules.Attendance.Application;

internal abstract record CheckInResult
{
    internal sealed record Data(object Value) : CheckInResult;
    internal sealed record Missing : CheckInResult;
    internal sealed record Denied : CheckInResult;
    internal sealed record Conflict(string Detail) : CheckInResult;
}
