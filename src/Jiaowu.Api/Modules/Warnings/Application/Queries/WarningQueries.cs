using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Warnings.Contracts;

namespace Jiaowu.Api.Modules.Warnings.Application.Queries;

internal sealed class WarningQueries(AppDbContext db, WarningAccess access)
{
    internal sealed record WarningCursor(DateTime CreatedAt, Guid Id);

    internal async Task<object> GetRules(Guid academicTermId, CancellationToken ct) =>
        await db.WarningRules.AsNoTracking().Where(x => x.AcademicTermId == academicTermId)
            .OrderBy(x => x.Type).Select(x => new { x.Id, Type = (int)x.Type, x.Name, x.Threshold, x.IsEnabled, x.NotifyStudent, x.NotifyCounselor, x.Description, x.AutoCheckEnabled, CheckDayOfWeek = x.CheckDayOfWeek ?? 0, x.CheckHour, x.CheckMinute, x.LastCheckAt })
            .ToListAsync(ct);

    private IQueryable<WarningRecord> Filtered(
        Guid? academicTermId, WarningType? type, string? keyword, int? grade,
        Guid? collegeId, Guid? majorId, Guid? administrativeClassId)
    {
        var q = access.ScopedWarningRecords();
        if (academicTermId.HasValue) q = q.Where(x => x.AcademicTermId == academicTermId);
        if (type.HasValue) q = q.Where(x => x.Type == type);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim();
            q = q.Where(x => x.Student!.StudentNumber.Contains(term) || x.Student.Name.Contains(term));
        }
        if (grade.HasValue) q = q.Where(x => x.Student!.AdministrativeClass!.Grade == grade.Value);
        if (collegeId.HasValue) q = q.Where(x => x.Student!.AdministrativeClass!.Major!.CollegeId == collegeId.Value);
        if (majorId.HasValue) q = q.Where(x => x.Student!.AdministrativeClass!.MajorId == majorId.Value);
        if (administrativeClassId.HasValue) q = q.Where(x => x.Student!.AdministrativeClassId == administrativeClassId.Value);
        return q;
    }

    internal async Task<CursorPagedResult<WarningRecordListItem>> GetRecords(
        Guid? academicTermId, WarningType? type, string? keyword, int? grade,
        Guid? collegeId, Guid? majorId, Guid? administrativeClassId,
        WarningCursor? after, int pageSize, CancellationToken ct)
    {
        var q = Filtered(academicTermId, type, keyword, grade, collegeId, majorId, administrativeClassId);
        if (after is not null)
        {
            q = q.Where(x => x.CreatedAt < after.CreatedAt ||
                x.CreatedAt == after.CreatedAt && x.Id.CompareTo(after.Id) < 0);
        }
        var rows = await q
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Take(pageSize + 1)
            .Select(x => new WarningRecordListItem(
                x.Id,
                x.StudentId,
                x.Student!.Name,
                x.Student.StudentNumber,
                x.Student.AdministrativeClass!.Grade,
                x.Student.AdministrativeClass.Major!.College!.Name,
                x.Student.AdministrativeClass.Major.Name,
                x.Student.AdministrativeClass!.Name,
                (int)x.Type,
                (int)x.Status,
                x.TriggerValue,
                x.Detail,
                x.AcknowledgedAt,
                x.AcknowledgeComment,
                x.CreatedAt))
            .ToListAsync(ct);
        var hasMore = rows.Count > pageSize;
        var items = rows.Take(pageSize).ToArray();
        var last = items.LastOrDefault();
        return new CursorPagedResult<WarningRecordListItem>(
            items,
            hasMore && last is not null
                ? CursorToken.Encode(new WarningCursor(last.CreatedAt, last.Id))
                : null,
            hasMore,
            pageSize);
    }

    internal async Task<object> GetRecordFilterOptions(Guid? academicTermId, CancellationToken ct)
    {
        var records = access.ScopedWarningRecords();
        if (academicTermId.HasValue) records = records.Where(x => x.AcademicTermId == academicTermId.Value);
        var students = records.Select(x => x.Student!).Distinct();
        return new
        {
            Grades = await students.Select(x => x.AdministrativeClass!.Grade).Distinct().OrderByDescending(x => x).ToListAsync(ct),
            Colleges = await students.Select(x => new { Id = x.AdministrativeClass!.Major!.CollegeId, x.AdministrativeClass.Major.College!.Name }).Distinct().OrderBy(x => x.Name).ToListAsync(ct),
            Majors = await students.Select(x => new { Id = x.AdministrativeClass!.MajorId, x.AdministrativeClass.Major!.Name, x.AdministrativeClass.Major.CollegeId }).Distinct().OrderBy(x => x.Name).ToListAsync(ct),
            Classes = await students.Select(x => new { Id = x.AdministrativeClassId, x.AdministrativeClass!.Name, x.AdministrativeClass.Grade, x.AdministrativeClass.MajorId }).Distinct().OrderByDescending(x => x.Grade).ThenBy(x => x.Name).ToListAsync(ct)
        };
    }

    internal async Task<List<IReadOnlyList<object?>>> ExportRows(
        Guid? academicTermId, WarningType? type, string? keyword, int? grade,
        Guid? collegeId, Guid? majorId, Guid? administrativeClassId, CancellationToken ct)
    {
        var query = Filtered(academicTermId, type, keyword, grade, collegeId, majorId, administrativeClassId);
        var data = query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Select(x => new
        {
            x.Student!.StudentNumber, x.Student.Name, Grade = x.Student.AdministrativeClass!.Grade,
            College = x.Student.AdministrativeClass.Major!.College!.Name,
            Major = x.Student.AdministrativeClass.Major.Name, Class = x.Student.AdministrativeClass.Name,
            x.Type, x.Status, x.TriggerValue, x.Detail, x.AcknowledgedAt, x.AcknowledgeComment, x.CreatedAt
        });
        var rows = new List<IReadOnlyList<object?>>();
        await foreach (var x in data.AsAsyncEnumerable().WithCancellation(ct))
            rows.Add([x.StudentNumber, x.Name, x.Grade, x.College, x.Major, x.Class, TypeLabel(x.Type),
                StatusLabel(x.Status), x.TriggerValue, x.Detail, x.AcknowledgedAt, x.AcknowledgeComment, x.CreatedAt]);
        return rows;
    }

    private static string TypeLabel(WarningType type) => SharedResourceText.Get(type switch
    {
        WarningType.FailedCredits => "Exports.Values.Warning.FailedCredits",
        WarningType.LowGPA => "Exports.Values.Warning.LowGpa",
        WarningType.Absenteeism => "Exports.Values.Warning.Absenteeism",
        WarningType.GraduationDelay => "Exports.Values.Warning.GraduationDelay",
        _ => "Exports.Values.Warning.Unknown"
    });

    private static string StatusLabel(WarningStatus status) => SharedResourceText.Get(status switch
    {
        WarningStatus.Active => "Exports.Values.Warning.Active",
        WarningStatus.Acknowledged => "Exports.Values.Warning.Acknowledged",
        WarningStatus.Resolved => "Exports.Values.Warning.Resolved",
        WarningStatus.Dismissed => "Exports.Values.Warning.Dismissed",
        _ => "Exports.Values.Warning.Unknown"
    });
}
