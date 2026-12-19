using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.CourseSelection.Application.Commands;

internal static class SelectionTransaction
{
    private static string ConflictMessage() =>
        SharedResourceText.Get("CourseSelection.Errors.TheRecordIsDuplicatedCapacityHasChangedOrRelatedDataIsNoLongerValid");

    public static Task<EnrollmentResult> ExecuteAsync(
        AppDbContext db, Func<Task<EnrollmentResult>> change, CancellationToken token) =>
        ExecuteAsync(db, change, result => result switch
        {
            EnrollmentResult.Enrolled or EnrollmentResult.Waitlisted or EnrollmentResult.Withdrawn or
                EnrollmentResult.RosterUpdated or EnrollmentResult.Removed or EnrollmentResult.Cancelled or
                EnrollmentResult.Closed => true,
            EnrollmentResult.Missing or EnrollmentResult.Forbidden or EnrollmentResult.Invalid or
                EnrollmentResult.Conflict => false,
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        }, () => new EnrollmentResult.Conflict(ConflictMessage()), token);

    public static Task<ConfigurationResult> ConfigureAsync(
        AppDbContext db, Func<Task<ConfigurationResult>> change, CancellationToken token) =>
        ExecuteAsync(db, change, result => result is ConfigurationResult.Created or ConfigurationResult.Saved,
            () => new ConfigurationResult.Conflict(ConflictMessage()), token);

    private static async Task<TResult> ExecuteAsync<TResult>(
        AppDbContext db, Func<Task<TResult>> change, Func<TResult, bool> succeeded,
        Func<TResult> conflict, CancellationToken token)
    {
        try
        {
            return await CommandTransaction.ExecuteAsync(db, change, succeeded, conflict, token);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is MySql.Data.MySqlClient.MySqlException { Number: 1062 or 1451 or 1452 } or
                Microsoft.Data.Sqlite.SqliteException { SqliteExtendedErrorCode: 1555 or 2067 or 787 })
        {
            token.ThrowIfCancellationRequested();
            return conflict();
        }
    }
}
