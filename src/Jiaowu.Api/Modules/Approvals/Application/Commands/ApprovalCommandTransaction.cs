using System.Data;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal enum ApprovalCommandStatus { Updated, Created, Assigned, Missing, Forbidden, Conflict, Invalid }

internal record ApprovalCommandResult(ApprovalCommandStatus Status, string? Detail = null, Guid? Id = null)
{
    public bool Succeeded => Status is ApprovalCommandStatus.Updated or ApprovalCommandStatus.Created or ApprovalCommandStatus.Assigned;

    public static ApprovalCommandResult Invalid(string detail) => new(ApprovalCommandStatus.Invalid, detail);
    public static ApprovalCommandResult Conflict(string detail) => new(ApprovalCommandStatus.Conflict, detail);
}

internal static class ApprovalCommandTransaction
{
    public static async Task<ApprovalCommandResult> ExecuteAsync(
        AppDbContext db, Func<Task<ApprovalCommandResult>> change, CancellationToken token,
        Func<string>? concurrencyMessage = null)
    {
        var committed = false;
        try
        {
            return await db.ExecuteInRetriableTransactionAsync(async transaction =>
            {
                // Recheck scope and state on every attempt, including execution strategy retries.
                db.ChangeTracker.Clear();
                var result = await change();
                if (!result.Succeeded) return result;

                await db.SaveChangesAsync(token);
                await transaction.CommitAsync(token);
                committed = true;
                return result;
            }, token, IsolationLevel.Serializable);
        }
        catch (DbUpdateConcurrencyException)
        {
            token.ThrowIfCancellationRequested();
            return ApprovalCommandResult.Conflict(concurrencyMessage?.Invoke() ??
                SharedResourceText.Get("Approvals.Request.RecordChanged"));
        }
        finally
        {
            // A rollback does not detach staged decisions, orders or notifications.
            if (!committed) db.ChangeTracker.Clear();
        }
    }
}
