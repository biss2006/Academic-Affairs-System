using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;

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
    public static Task<ApprovalCommandResult> ExecuteAsync(
        AppDbContext db, Func<Task<ApprovalCommandResult>> change, CancellationToken token,
        Func<string>? concurrencyMessage = null) =>
        CommandTransaction.ExecuteAsync(db, change, result => result.Succeeded,
            () => ApprovalCommandResult.Conflict(concurrencyMessage?.Invoke() ??
                SharedResourceText.Get("Approvals.Request.RecordChanged")), token);
}
