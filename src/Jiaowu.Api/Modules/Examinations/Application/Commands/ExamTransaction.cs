using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Caching;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Examinations.Application.Commands;

internal static class ExamTransaction
{
    public static Task<ExamResult> ExecuteMakeupAsync(
        AppDbContext db, Func<Task<ExamResult>> change, CancellationToken token,
        string conflictKey = "MakeupExams.Session.DuplicateOrChanged") =>
        ExecuteAsync(db, null, change, token, conflictKey);

    public static async Task<ExamResult> ExecuteAsync(
        AppDbContext db, IAppCache? cache, Func<Task<ExamResult>> change,
        CancellationToken token, string conflictKey = "Exams.Session.DuplicateOrChanged")
    {
        static bool Succeeded(ExamResult result) => result.Status is ExamStatus.Created or ExamStatus.Updated;
        ExamResult Conflict() => ExamResult.Conflict(SharedResourceText.Get(conflictKey));

        ExamResult result;
        try
        {
            result = await CommandTransaction.ExecuteAsync(db, change, Succeeded, Conflict, token);
        }
        catch (DbUpdateException)
        {
            token.ThrowIfCancellationRequested();
            return Conflict();
        }

        if (cache is not null && Succeeded(result))
            await cache.RemoveByTagAsync(AppCacheTags.Timetables, token);
        return result;
    }
}
