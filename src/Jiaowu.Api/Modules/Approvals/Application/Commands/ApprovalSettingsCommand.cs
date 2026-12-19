using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Approvals.Application.Queries;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal sealed class ApprovalSettingsCommand(AppDbContext db)
{
    public Task<ApprovalCommandResult> SaveRouteAsync(string type, string role, CancellationToken ct)
    {
        if (!CourseApprovalRouting.IsValidRoute(type, role))
            return Task.FromResult(ApprovalCommandResult.Invalid(SharedResourceText.Get("Approvals.Workflow.TypeOrRoleInvalid")));

        return SaveAsync(async () =>
        {
            var setting = await db.ApprovalRouteSettings.SingleOrDefaultAsync(x => x.Type == type, ct);
            if (setting is null)
                db.ApprovalRouteSettings.Add(new ApprovalRouteSetting { Type = type, ReviewerRole = role });
            else
                setting.ReviewerRole = role;
        }, ct);
    }

    public async Task<ApprovalCommandResult> SaveWindowAsync(string type, DateTimeOffset? start, DateTimeOffset? end, CancellationToken ct)
    {
        if (!ApprovalWindowQueries.Types.Contains(type, StringComparer.Ordinal))
            return new ApprovalCommandResult(ApprovalCommandStatus.Missing);
        if (start >= end)
            return ApprovalCommandResult.Invalid(SharedResourceText.Get("ApprovalApplicationWindows.Messages.EndMustFollowStart"));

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

    public async Task<ApprovalCommandResult> SaveArchiveAsync(string type, IReadOnlyList<string>? departments, CancellationToken ct)
    {
        if (!ApprovalArchiveQueries.Types.Contains(type, StringComparer.Ordinal))
            return new ApprovalCommandResult(ApprovalCommandStatus.Missing);
        if (departments is null || departments.Count > 20 || departments.Any(x => x is null || x.Trim().Length > 100))
            return ApprovalCommandResult.Invalid(SharedResourceText.Get("ApprovalArchiveSettings.Messages.DepartmentLimits"));
        var json = JsonSerializer.Serialize(departments.Select(x => x.Trim()).Where(x => x.Length > 0).Distinct(StringComparer.Ordinal).ToArray());
        if (json.Length > 2000)
            return ApprovalCommandResult.Invalid(SharedResourceText.Get("ApprovalArchiveSettings.Messages.DepartmentNamesTooLong"));

        return await SaveAsync(async () =>
        {
            var item = await db.ApprovalArchiveSettings.SingleOrDefaultAsync(x => x.ApprovalType == type, ct);
            if (item is null)
                db.ApprovalArchiveSettings.Add(new ApprovalArchiveSetting { ApprovalType = type, DepartmentsJson = json });
            else
                item.DepartmentsJson = json;
        }, ct);
    }

    private Task<ApprovalCommandResult> SaveAsync(Func<Task> update, CancellationToken ct) =>
        ApprovalCommandTransaction.ExecuteAsync(db, async () =>
        {
            await update();
            return new ApprovalCommandResult(ApprovalCommandStatus.Updated);
        }, ct);
}
