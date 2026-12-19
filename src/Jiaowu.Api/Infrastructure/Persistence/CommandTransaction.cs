using System.Data;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

internal static class CommandTransaction
{
    // The command owns the scoped context. Load mutable state inside each attempt.
    public static async Task<TResult> ExecuteAsync<TResult>(
        AppDbContext db, Func<Task<TResult>> change, Func<TResult, bool> succeeded,
        Func<TResult>? concurrencyConflict, CancellationToken token)
    {
        var committed = false;
        try
        {
            return await db.ExecuteInRetriableTransactionAsync(async transaction =>
            {
                // Recheck scope and state on every attempt, including execution strategy retries.
                db.ChangeTracker.Clear();
                var result = await change();
                if (!succeeded(result)) return result;

                await db.SaveChangesAsync(token);
                await transaction.CommitAsync(token);
                committed = true;
                return result;
            }, token, IsolationLevel.Serializable);
        }
        catch (DbUpdateConcurrencyException) when (concurrencyConflict is not null)
        {
            token.ThrowIfCancellationRequested();
            return concurrencyConflict();
        }
        finally
        {
            // A rollback does not detach staged decisions, orders or notifications.
            if (!committed) db.ChangeTracker.Clear();
        }
    }
}
