using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Modules.Graduation.Application.Commands;

internal static class GraduationTransaction
{
    public static bool Busy(AuditCalculationStatus status) =>
        status is AuditCalculationStatus.Queued or AuditCalculationStatus.Running;

    public static Task<GraduationResult> WriteAsync(AppDbContext db, Func<Task<GraduationResult>> change, CancellationToken token) =>
        CommandTransaction.ExecuteAsync(db, change, result => result.Status is GraduationStatus.Saved or
            GraduationStatus.Queued or GraduationStatus.Created or GraduationStatus.Found or GraduationStatus.Failed,
            () => GraduationResult.Conflict("GraduationAudits.Batch.Changed"), token);
}
