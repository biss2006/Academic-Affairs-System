using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Warnings.Contracts;

namespace Jiaowu.Api.Modules.Warnings.Application.Queries;

internal sealed class RiskCaseQueries(AppDbContext db, WarningAccess access)
{
    internal async Task<WarningResult> GetMyWarnings(CancellationToken ct)
    {
        var sid = await access.GetStudentIdAsync(ct);
        if (sid is null) return new WarningResult.Unlinked();
        return new WarningResult.Data(await db.WarningRecords.AsNoTracking().Where(x => x.StudentId == sid).OrderByDescending(x => x.CreatedAt)
            .Select(x => new { x.Id, Type = (int)x.Type, Status = (int)x.Status, x.TriggerValue, x.Detail, x.AcknowledgedAt, x.AcknowledgeComment, x.CreatedAt, TermName = x.AcademicTermId })
            .ToListAsync(ct));
    }

    internal async Task<WarningResult> GetMyRiskCases(CancellationToken ct)
    {
        var studentId = await access.GetStudentIdAsync(ct);
        if (studentId is null) return new WarningResult.Unlinked();
        return new WarningResult.Data(await db.AcademicRiskCases.AsNoTracking()
            .Where(x => x.StudentId == studentId)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new AcademicRiskCaseStudentItem(x.Id, (int)x.Status,
                x.FollowUpDueDate, x.ReviewDate,
                x.Entries.OrderByDescending(entry => entry.OccurredAt).Select(entry =>
                    new AcademicRiskCaseEntryItem(entry.Id, (int)entry.Type, entry.Content,
                        entry.OccurredAt, entry.RecordedByUser!.DisplayName)).ToList()))
            .ToListAsync(ct));
    }

    internal async Task<WarningResult> GetRiskCases(
        bool mineOnly = false, int? page = null, int? pageSize = null,
        CancellationToken ct = default)
    {
        var q = db.AcademicRiskCases.AsNoTracking();
        if (!access.IsRiskManager || mineOnly)
            q = q.Where(x => x.AssignedCounselorUserId == access.UserId);

        var ordered = q.OrderBy(x => x.Status).ThenBy(x => x.FollowUpDueDate).ThenBy(x => x.Id);
        var projection = ordered.Select(x => new AcademicRiskCaseListItem(x.Id, x.WarningRecordId, x.StudentId,
                x.Student!.Name, x.Student.StudentNumber, x.Student.AdministrativeClass!.Name,
                (int)x.WarningRecord!.Type, (int)x.Status, x.FollowUpDueDate, x.ReviewDate,
                x.TaskCompletedAt, x.AssignedCounselorUser!.DisplayName, x.CreatedAt));
        if (!page.HasValue && !pageSize.HasValue) return new WarningResult.Data(await projection.ToListAsync(ct));
        var normalizedPage = Math.Max(1, page ?? 1);
        var normalizedPageSize = Math.Clamp(pageSize ?? 20, 1, 100);
        var total = await q.CountAsync(ct);
        var items = await projection.Skip((normalizedPage - 1) * normalizedPageSize)
            .Take(normalizedPageSize).ToListAsync(ct);
        return new WarningResult.Data(new PagedResult<AcademicRiskCaseListItem>(items, total, normalizedPage, normalizedPageSize));
    }

    internal async Task<WarningResult> GetRiskCase(Guid id, CancellationToken ct)
    {
        var query = RiskCaseQuery().Where(x => x.Id == id);
        if (!access.IsRiskManager)
            query = query.Where(x => x.AssignedCounselorUserId == access.UserId);
        var item = await query.FirstOrDefaultAsync(ct);
        if (item is null)
        {
            if (!access.IsRiskManager && await db.AcademicRiskCases.AnyAsync(x => x.Id == id, ct))
                return new WarningResult.Denied();
            return new WarningResult.Missing();
        }
        return new WarningResult.Data(new AcademicRiskCaseDetail(item.Id, item.WarningRecordId, item.StudentId,
            item.Student!.Name, item.Student.StudentNumber, item.Student.AdministrativeClass!.Name,
            item.WarningRecord!.Detail, (int)item.Status, item.FollowUpDueDate, item.ReviewDate,
            item.TaskCompletedAt, item.AssignedCounselorUser!.DisplayName,
            item.Entries.OrderByDescending(x => x.OccurredAt).Select(x => new AcademicRiskCaseEntryItem(
                x.Id, (int)x.Type, x.Content, x.OccurredAt, x.RecordedByUser!.DisplayName)).ToList()));
    }

    private IQueryable<AcademicRiskCase> RiskCaseQuery() => db.AcademicRiskCases.AsNoTracking()
        .Include(x => x.Student).ThenInclude(x => x!.AdministrativeClass)
        .Include(x => x.WarningRecord).Include(x => x.AssignedCounselorUser)
        .Include(x => x.Entries).ThenInclude(x => x.RecordedByUser);
}
