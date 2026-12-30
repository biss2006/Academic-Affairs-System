namespace Jiaowu.Api.Modules.Evaluations.Application;

internal abstract record EvaluationResult
{
    internal sealed record Data(object Value) : EvaluationResult;
    internal sealed record Created(Guid Id) : EvaluationResult;
    internal sealed record Invalid(string Detail) : EvaluationResult;
    internal sealed record Conflict(string Detail) : EvaluationResult;
    internal sealed record Missing(string? Detail = null) : EvaluationResult;
    internal sealed record Denied : EvaluationResult;
    internal sealed record Saved : EvaluationResult;
}
