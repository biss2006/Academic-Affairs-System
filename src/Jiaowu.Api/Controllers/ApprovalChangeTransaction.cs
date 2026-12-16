using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Approvals.Application.Commands;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

internal static class ApprovalChangeTransaction
{
    public static Task<ActionResult> ExecuteAsync(AppDbContext db, Func<Task<ActionResult>> change, CancellationToken token) =>
        ApprovalCommandTransaction.ExecuteAsync(db, change,
            result => result is CreatedResult or OkObjectResult or NoContentResult, token);
}
