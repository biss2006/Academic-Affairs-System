using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Operations.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Operations.Application.Queries;

internal sealed class FailedJobQueries(AppDbContext db)
{
    public static BackgroundJobKind? ParseKind(string? kind)
    {
        var value = kind?.Trim();
        return Enum.TryParse<BackgroundJobKind>(value, out var parsed) && Enum.IsDefined(parsed) &&
            parsed.ToString() == value ? parsed : null;
    }

    private IEnumerable<IQueryable<FailedJobRow>> Filter(BackgroundJobKind? kind, DateTime from, DateTime? to)
    {
        var sources = new FailedJobSources(db).For(kind).Select(source =>
        {
            var jobs = source.Where(x => x.CreatedAt >= from);
            return to.HasValue ? jobs.Where(x => x.CreatedAt <= to.Value) : jobs;
        });
        return sources;
    }

    public Task<int> CountAsync(DateTime from, CancellationToken ct) =>
        CountAsync(null, from, null, ct);

    private Task<int> CountAsync(BackgroundJobKind? kind, DateTime from, DateTime? to, CancellationToken ct) =>
        Filter(kind, from, to).Select(source => source.Select(x => x.Id))
            .Aggregate((left, right) => left.Concat(right)).CountAsync(ct);

    internal IQueryable<FailedJobRow> Page(BackgroundJobKind? kind, DateTime from, DateTime? to, int page, int size) =>
        Filter(kind, from, to).Aggregate((left, right) => left.Concat(right))
            .OrderByDescending(x => x.CompletedAt ?? x.CreatedAt)
            .ThenBy(x => x.Kind).ThenByDescending(x => x.Id)
            .Skip((page - 1) * size).Take(size);

    public async Task<PagedResult<FailedBackgroundJobItem>> ReadAsync(
        BackgroundJobKind? kind, DateTime from, DateTime? to, int page, int size,
        Func<FailedJobRow, int, FailedBackgroundJobItem> present, CancellationToken ct)
    {
        var total = await CountAsync(kind, from, to, ct);
        if (total <= (page - 1) * size) return new([], total, page, size);

        var rows = await Page(kind, from, to, page, size).ToListAsync(ct);
        var ids = rows.Select(x => x.Id).ToArray();
        var attempts = await db.BackgroundJobOutboxMessages.AsNoTracking()
            .WhereIn(ids, x => x.JobId)
            .Select(x => new { x.JobKind, x.JobId, x.ProcessingAttempts, x.LastError })
            .ToDictionaryAsync(x => (x.JobKind, x.JobId), ct);
        var items = rows.Select(row =>
        {
            var attempt = attempts.GetValueOrDefault((row.Kind, row.Id));
            var item = present(row, attempt?.ProcessingAttempts ?? 0);
            return row.Kind == BackgroundJobKind.ComprehensiveAssessmentCalculation &&
                !string.IsNullOrWhiteSpace(attempt?.LastError)
                ? item with { ErrorMessage = attempt.LastError } : item;
        }).ToArray();
        return new(items, total, page, size);
    }
}
