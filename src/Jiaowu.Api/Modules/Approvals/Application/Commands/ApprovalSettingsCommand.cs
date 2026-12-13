using System.Data;
using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Approvals.Application.Queries;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal abstract record ApprovalSettingResult
{
    public sealed record UnknownType : ApprovalSettingResult;
    public sealed record Invalid(string Message) : ApprovalSettingResult;
    public sealed record Saved : ApprovalSettingResult;
}

internal sealed class ApprovalSettingsCommand(AppDbContext db)
{
    public async Task<ApprovalSettingResult> SaveWindowAsync(string type, DateTimeOffset? start, DateTimeOffset? end, CancellationToken ct)
    {
        if (!ApprovalWindowQueries.Types.Contains(type, StringComparer.Ordinal))
            return new ApprovalSettingResult.UnknownType();
        if (start >= end)
            return new ApprovalSettingResult.Invalid(SharedResourceText.Get("ApprovalApplicationWindows.Messages.EndMustFollowStart"));

        return await SaveAsync(async () =>
        {
            var item = await db.ApprovalApplicationWindows.SingleOrDefaultAsync(x => x.ApprovalType == type, ct);
            if (item is null)
            {
                item = new ApprovalApplicationWindow { ApprovalType = type };
                db.ApprovalApplicationWindows.Add(item);
            }
            item.StartsAtUtc = start?.UtcDateTime;
            item.EndsAtUtc = end?.UtcDateTime;
        }, ct);
    }

    public async Task<ApprovalSettingResult> SaveArchiveAsync(string type, IReadOnlyList<string>? departments, CancellationToken ct)
    {
        if (!ApprovalArchiveQueries.Types.Contains(type, StringComparer.Ordinal))
            return new ApprovalSettingResult.UnknownType();
        if (departments is null || departments.Count > 20 || departments.Any(x => x is null || x.Trim().Length > 100))
            return new ApprovalSettingResult.Invalid(SharedResourceText.Get("ApprovalArchiveSettings.Messages.DepartmentLimits"));
        var json = JsonSerializer.Serialize(departments.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.Ordinal).ToArray());
        if (json.Length > 2000)
            return new ApprovalSettingResult.Invalid(SharedResourceText.Get("ApprovalArchiveSettings.Messages.DepartmentNamesTooLong"));

        return await SaveAsync(async () =>
        {
            var item = await db.ApprovalArchiveSettings.SingleOrDefaultAsync(x => x.ApprovalType == type, ct);
            if (item is null)
                db.ApprovalArchiveSettings.Add(new ApprovalArchiveSetting { ApprovalType = type, DepartmentsJson = json });
            else
                item.DepartmentsJson = json;
        }, ct);
    }

    private Task<ApprovalSettingResult> SaveAsync(Func<Task> update, CancellationToken ct)
    {
        var retry = false;
        return db.ExecuteInRetriableTransactionAsync<ApprovalSettingResult>(async transaction =>
        {
            if (retry) db.ChangeTracker.Clear();
            retry = true;
            await update();
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return new ApprovalSettingResult.Saved();
        }, ct, IsolationLevel.Serializable);
    }
}
