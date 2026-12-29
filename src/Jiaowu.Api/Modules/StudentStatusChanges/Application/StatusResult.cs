namespace Jiaowu.Api.Modules.StudentStatusChanges.Application;

internal abstract record StatusResult
{
    internal sealed record Data(object Value) : StatusResult;
    internal sealed record Created(object Value) : StatusResult;
    internal sealed record Invalid(string Detail) : StatusResult;
    internal sealed record InvalidReview(string Title, string Detail) : StatusResult;
    internal sealed record Blocked(string Detail) : StatusResult;
    internal sealed record Missing : StatusResult;
    internal sealed record Denied : StatusResult;
    internal sealed record Saved : StatusResult;
}
