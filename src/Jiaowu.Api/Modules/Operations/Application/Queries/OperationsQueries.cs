using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Operations.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Operations.Application.Queries;

internal sealed class OperationsQueries(AppDbContext db)
{
    public async Task<bool> IsSwaggerEnabledAsync(CancellationToken cancellationToken) =>
        await db.SystemFeatureSettings.AsNoTracking()
            .Where(x => x.Key == SystemFeatureKeys.SwaggerDocumentation)
            .Select(x => (bool?)x.IsEnabled)
            .SingleOrDefaultAsync(cancellationToken) ?? false;

    public async Task<PagedResult<AuditLogItem>> AuditLogsAsync(
        int page = 1,
        int pageSize = 20,
        string? method = null,
        int? statusCode = null,
        string? userName = null,
        string? path = null,
        string? requestId = null,
        DateTime? from = null,
        DateTime? to = null,
        CancellationToken cancellationToken = default)
    {
        var query = db.AuditLogs.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(method))
        {
            var normalizedMethod = method.Trim().ToUpperInvariant();
            query = query.Where(x => x.Method == normalizedMethod);
        }
        if (statusCode.HasValue)
            query = query.Where(x => x.StatusCode == statusCode.Value);
        if (!string.IsNullOrWhiteSpace(userName))
        {
            var normalizedUser = userName.Trim();
            query = query.Where(x =>
                x.UserName != null && x.UserName.Contains(normalizedUser));
        }
        if (!string.IsNullOrWhiteSpace(path))
        {
            var normalizedPath = path.Trim();
            query = query.Where(x => x.Path.Contains(normalizedPath));
        }
        if (!string.IsNullOrWhiteSpace(requestId))
        {
            var normalizedRequestId = requestId.Trim();
            query = query.Where(x => x.RequestId == normalizedRequestId);
        }
        query = query.Where(x =>
            x.CreatedAt >= (from ?? DateTime.UtcNow.AddDays(-1)));
        if (to.HasValue)
            query = query.Where(x => x.CreatedAt <= to.Value);

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new AuditLogItem(
                x.Id,
                x.UserName,
                x.Method,
                x.Path,
                x.StatusCode,
                x.IpAddress,
                x.RequestId,
                x.DurationMilliseconds,
                x.UserAgent,
                x.ErrorType,
                x.CreatedAt))
            .ToListAsync(cancellationToken);
        return new PagedResult<AuditLogItem>(items, total, page, pageSize);
    }
}
