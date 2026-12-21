using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Scheduling.Application.Commands;

internal static class ScheduleTransaction
{
    public static async Task<ScheduleResult> ExecuteAsync(
        AppDbContext db, Func<Task<ScheduleResult>> change, CancellationToken token,
        string conflictKey = "Schedules.Plan.DuplicateOrInvalidReferences")
    {
        try
        {
            return await ExecuteCoreAsync(db, change, token);
        }
        catch (DbUpdateException ex) when (ex.InnerException is
            MySql.Data.MySqlClient.MySqlException { Number: 1062 or 1451 or 1452 } or
            Microsoft.Data.Sqlite.SqliteException { SqliteExtendedErrorCode: 1555 or 2067 or 787 })
        {
            token.ThrowIfCancellationRequested();
            return ScheduleResult.Conflict(SharedResourceText.Get(conflictKey));
        }
    }

    public static Task<ScheduleResult> ExecuteCoreAsync(
        AppDbContext db, Func<Task<ScheduleResult>> change, CancellationToken token) =>
        CommandTransaction.ExecuteAsync(db, change,
            result => result.Status is ScheduleStatus.Created or ScheduleStatus.Updated or ScheduleStatus.Queued,
            () => ScheduleResult.Conflict(SharedResourceText.Get("Schedules.Job.Changed")), token);
}
