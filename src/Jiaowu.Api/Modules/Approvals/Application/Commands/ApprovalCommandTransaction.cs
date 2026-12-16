using System.Data;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal enum ApprovalCommandStatus { Updated, Created, Assigned, Missing, Forbidden, Conflict, Invalid }

internal sealed record ApprovalCommandResult(ApprovalCommandStatus Status, string? Detail = null, Guid? Id = null)
{
    public bool Succeeded => Status is ApprovalCommandStatus.Updated or ApprovalCommandStatus.Created or ApprovalCommandStatus.Assigned;

    public static ApprovalCommandResult Invalid(string detail) => new(ApprovalCommandStatus.Invalid, detail);
    public static ApprovalCommandResult Conflict(string detail) => new(ApprovalCommandStatus.Conflict, detail);
}

internal static class ApprovalCommandTransaction
{
    public static Task<ApprovalCommandResult> ExecuteAsync(
        AppDbContext db, Func<Task<ApprovalCommandResult>> change, CancellationToken token) =>
        ExecuteAsync(db, change, result => result.Succeeded, token);

    // Recheck scope and state on every attempt, including execution strategy retries.
    public static Task<TResult> ExecuteAsync<TResult>(
        AppDbContext db, Func<Task<TResult>> change, Func<TResult, bool> succeeded, CancellationToken token) =>
        db.ExecuteInRetriableTransactionAsync(async transaction =>
        {
            db.ChangeTracker.Clear();
            var result = await change();
            if (succeeded(result))
            {
                await db.SaveChangesAsync(token);
                await transaction.CommitAsync(token);
            }
            return result;
        }, token, IsolationLevel.Serializable);
}
