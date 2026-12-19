using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Modules.Grades.Application.Commands;

internal static class GradeCommandTransaction
{
    public static Task<GradeCommandResult> ExecuteAsync(
        AppDbContext db, Func<Task<GradeCommandResult>> change, CancellationToken token) =>
        CommandTransaction.ExecuteAsync(db, change,
            result => result switch
            {
                ComponentsSubmitted or BatchSubmitted or ExperimentScoresImported or
                    EvaluationsApplied or GradesImported => true,
                GradeImportErrors => false,
                GradeEntryResult entry => entry.Status is GradeEntryStatus.Created or GradeEntryStatus.Updated,
                _ => throw new ArgumentOutOfRangeException(nameof(result))
            },
            () => GradeEntryResult.Conflict(SharedResourceText.Get("Grades.Errors.RecordChanged")), token);
}
