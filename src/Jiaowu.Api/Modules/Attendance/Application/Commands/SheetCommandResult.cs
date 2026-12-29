namespace Jiaowu.Api.Modules.Attendance.Application.Commands;

internal abstract record SheetCommandResult
{
    internal sealed record Created(object Value) : SheetCommandResult;
    internal sealed record Imported(int Updated) : SheetCommandResult;
    internal sealed record Saved : SheetCommandResult;
    internal sealed record Missing : SheetCommandResult;
    internal sealed record Denied : SheetCommandResult;
    internal sealed record Conflict(string ResourceKey) : SheetCommandResult;
}
