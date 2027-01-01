using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.BaseData.Application.Commands;

internal sealed record CatalogImportOutcome(
    ExcelImportResult? Result = null,
    IReadOnlyList<string>? Errors = null,
    bool Conflict = false);

internal static class CatalogImportTransaction
{
    internal static async Task<CatalogImportOutcome> RunAsync(
        AppDbContext db, IAppCache cache, string cacheTag, bool validateOnly,
        Func<List<string>, Task<ExcelImportResult>> apply, CancellationToken cancellationToken)
    {
        var outcome = await db.ExecuteInRetriableTransactionAsync<CatalogImportOutcome>(
            async transaction =>
            {
                db.ChangeTracker.Clear();
                var errors = new List<string>();
                try
                {
                    var result = await apply(errors);
                    if (errors.Count > 0)
                        return new CatalogImportOutcome(Errors: errors);

                    await db.SaveChangesAsync(cancellationToken);
                    if (validateOnly)
                        return new CatalogImportOutcome(result with { Preview = true });

                    await transaction.CommitAsync(cancellationToken);
                    return new CatalogImportOutcome(result);
                }
                catch (DbUpdateException)
                {
                    return new CatalogImportOutcome(Conflict: true);
                }
                finally
                {
                    // Disposing an uncommitted transaction rolls it back. Detached rows cannot leak into a retry.
                    db.ChangeTracker.Clear();
                }
            },
            cancellationToken);

        if (outcome.Result is { Preview: false })
            await cache.RemoveByTagAsync(cacheTag, cancellationToken);
        return outcome;
    }
}
