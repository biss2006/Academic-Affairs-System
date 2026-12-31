namespace Jiaowu.Api.Modules.Warnings.Application;

internal abstract record WarningResult
{
    internal sealed record Data(object Value) : WarningResult;
    internal sealed record Missing : WarningResult;
    internal sealed record Denied : WarningResult;
    internal sealed record Unlinked : WarningResult;
    internal sealed record Invalid(string Detail) : WarningResult;
    internal sealed record BadRule(string Title) : WarningResult;
    internal sealed record Conflict(string Detail) : WarningResult;
    internal sealed record Saved : WarningResult;
}
