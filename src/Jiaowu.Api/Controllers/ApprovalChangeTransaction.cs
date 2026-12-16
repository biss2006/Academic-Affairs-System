using System.Data;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

internal static class ApprovalChangeTransaction
{
    // Reload scope and state on every attempt. Only successful commands persist staged changes.
    public static Task<ActionResult> ExecuteAsync(AppDbContext db, Func<Task<ActionResult>> change, CancellationToken token) =>
        db.ExecuteInRetriableTransactionAsync(async transaction =>
        {
            db.ChangeTracker.Clear();
            var result = await change();
            if (result is CreatedResult or OkObjectResult or NoContentResult)
            {
                await db.SaveChangesAsync(token);
                await transaction.CommitAsync(token);
            }
            return result;
        }, token, IsolationLevel.Serializable);
}
