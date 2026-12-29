
namespace Jiaowu.Api.Modules.PhysicalFitness.Application;

internal abstract record FitnessResult
{
    internal sealed record Data(object Value) : FitnessResult;
    internal sealed record Created(Guid Id) : FitnessResult;
    internal sealed record Invalid(string Detail) : FitnessResult;
    internal sealed record InvalidFile(IReadOnlyList<string> Errors) : FitnessResult;
    internal sealed record InvalidCursor(string Detail) : FitnessResult;
    internal sealed record Blocked(string Detail) : FitnessResult;
    internal sealed record Missing : FitnessResult;
    internal sealed record Deleted : FitnessResult;
}
