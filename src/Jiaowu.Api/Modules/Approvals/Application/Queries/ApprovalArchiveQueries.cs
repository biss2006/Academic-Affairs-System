using System.Text.Json;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Queries;

internal static class ApprovalArchiveQueries
{
    public static async Task<string[]> ReadAsync(AppDbContext db, string type, CancellationToken ct) =>
        Parse(await db.ApprovalArchiveSettings.AsNoTracking().Where(x => x.ApprovalType == type).Select(x => x.DepartmentsJson).SingleOrDefaultAsync(ct));

    public static string[] Parse(string? json) => json is null ? [] : JsonSerializer.Deserialize<string[]>(json) ?? [];
}
