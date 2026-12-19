using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Modules.Experiments.Application.Commands;

internal static class ExperimentTransaction
{
    public static Task<ExperimentResult> ExecuteAsync(
        AppDbContext db, Func<Task<ExperimentResult>> change, CancellationToken token) =>
        CommandTransaction.ExecuteAsync(db, change,
            result => result.Status is ExperimentStatus.Updated or ExperimentStatus.Created or
                ExperimentStatus.Queued or ExperimentStatus.Found,
            () => ExperimentResult.Conflict(SharedResourceText.Get("Experiments.Errors.RecordChanged")), token);
}
