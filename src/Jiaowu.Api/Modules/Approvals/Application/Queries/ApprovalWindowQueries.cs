using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Queries;

internal static class ApprovalWindowQueries
{
    public static async Task<bool> IsOpenAsync(AppDbContext db, string type, DateTime nowUtc, CancellationToken ct)
    {
        var window = await db.ApprovalApplicationWindows.AsNoTracking()
            .SingleOrDefaultAsync(x => x.ApprovalType == type, ct);
        return window is null || ((!window.StartsAtUtc.HasValue || nowUtc >= window.StartsAtUtc.Value) &&
                                  (!window.EndsAtUtc.HasValue || nowUtc < window.EndsAtUtc.Value));
    }
}
