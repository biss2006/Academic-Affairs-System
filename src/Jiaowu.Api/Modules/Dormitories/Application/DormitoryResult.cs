namespace Jiaowu.Api.Modules.Dormitories.Application;

internal abstract record DormitoryResult
{
    internal sealed record Data(object Value) : DormitoryResult;
    internal sealed record Queued(object Value) : DormitoryResult;
    internal sealed record Invalid(string Detail, string? Title = null) : DormitoryResult;
    internal sealed record Blocked(string Detail) : DormitoryResult;
    internal sealed record Missing : DormitoryResult;
    internal sealed record Denied : DormitoryResult;
    internal sealed record Saved : DormitoryResult;
}
