namespace Jiaowu.Api.Modules.Attendance.Application.Queries;

internal abstract record AttendanceRecordResult
{
    internal sealed record Records(IReadOnlyList<object> Items) : AttendanceRecordResult;
    internal sealed record Conflict(string ResourceKey) : AttendanceRecordResult;
}
