using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace Jiaowu.Api.Tests;

internal sealed class SimulatedCommitFailure : Exception;

internal sealed class CommitRetryStrategyFactory(ExecutionStrategyDependencies dependencies) : IExecutionStrategyFactory
{
    public IExecutionStrategy Create() => new CommitRetryStrategy(dependencies);
}

internal sealed class CommitRetryStrategy(ExecutionStrategyDependencies dependencies)
    : ExecutionStrategy(dependencies, 1, TimeSpan.Zero)
{
    protected override bool ShouldRetryOn(Exception exception) => exception is SimulatedCommitFailure;
}

internal sealed class CommitFailureInterceptor(bool afterCommit) : DbTransactionInterceptor
{
    public bool Armed { get; set; }
    public int Failures { get; private set; }

    public override ValueTask<InterceptionResult> TransactionCommittingAsync(DbTransaction transaction,
        TransactionEventData eventData, InterceptionResult result, CancellationToken cancellationToken = default)
    {
        if (Armed && !afterCommit) Fail();
        return ValueTask.FromResult(result);
    }

    public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
        CancellationToken cancellationToken = default)
    {
        if (Armed && afterCommit) Fail();
        return Task.CompletedTask;
    }

    private void Fail()
    {
        Armed = false;
        Failures++;
        throw new SimulatedCommitFailure();
    }
}
