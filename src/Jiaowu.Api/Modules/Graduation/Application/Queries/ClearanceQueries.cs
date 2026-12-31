using Jiaowu.Api.Modules.Graduation.Contracts;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Graduation.Application.Queries;

internal sealed class ClearanceQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private readonly ClearanceAccess access = new(db, currentUserDataScope);

    internal async Task<GraduationResult> GetBatches(CancellationToken token)
    {
        var batches = await db.GraduationClearanceBatches.AsNoTracking()
            .OrderByDescending(x => x.GraduationYear)
            .ThenByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Select(x => new
            {
                x.Id, x.Name, x.GraduationYear, x.Status, x.Notes,
                x.ClosedAt, x.CreatedAt, ItemCount = x.Items.Count
            }).ToListAsync(token);
        var statistics = await access.ScopedRecords().AsNoTracking()
            .GroupBy(x => x.GraduationClearanceItem!.GraduationClearanceBatchId)
            .Select(group => new
            {
                BatchId = group.Key,
                StudentCount = group.Select(x => x.StudentId).Distinct().Count(),
                RecordCount = group.Count(),
                CompletedCount = group.Count(x =>
                    x.Status != GraduationClearanceRecordStatus.Pending)
            }).ToDictionaryAsync(x => x.BatchId, token);
        return GraduationResult.Found(batches.Select(batch =>
        {
            statistics.TryGetValue(batch.Id, out var summary);
            return new
            {
                batch.Id, batch.Name, batch.GraduationYear, batch.Status,
                batch.Notes, batch.ClosedAt, batch.CreatedAt, batch.ItemCount,
                StudentCount = summary?.StudentCount ?? 0,
                RecordCount = summary?.RecordCount ?? 0,
                CompletedCount = summary?.CompletedCount ?? 0
            };
        }));
    }

    internal async Task<GraduationResult> GetBatch(
        Guid id,
        GraduationClearanceStudentCursor? after,
        int pageSize,
        string? keyword,
        string? progress,
        CancellationToken token)
    {
        var normalizedProgress = progress?.Trim();
        if (normalizedProgress is not null and not "Pending" and not "Completed")
            return GraduationResult.Invalid(SharedResourceText.Get("GraduationClearance.Messages.InvalidProgressFilter"));

        var batch = await db.GraduationClearanceBatches.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id, x.Name, x.GraduationYear, x.Status,
                x.Notes, x.ClosedAt, x.CreatedAt,
                Items = x.Items.OrderBy(item => item.SortOrder).Select(item => new
                {
                    item.Id, item.Code, item.Name, item.ResponsibleUnit,
                    item.ResponsibleRole, item.IsRequired, item.SortOrder
                })
            }).FirstOrDefaultAsync(token);
        if (batch is null) return GraduationResult.Missing();

        var records = access.ScopedRecords().AsNoTracking()
            .Where(x => x.GraduationClearanceItem!.GraduationClearanceBatchId == id);
        var summary = await records
            .GroupBy(_ => 1)
            .Select(group => new
            {
                StudentCount = group.Select(x => x.StudentId).Distinct().Count(),
                RecordCount = group.Count(),
                CompletedCount = group.Count(x =>
                    x.Status != GraduationClearanceRecordStatus.Pending)
            })
            .FirstOrDefaultAsync(token);

        var students = db.Students.AsNoTracking()
            .Where(student => records.Any(record => record.StudentId == student.Id));
        var normalizedKeyword = keyword?.Trim();
        if (!string.IsNullOrWhiteSpace(normalizedKeyword))
            students = students.Where(student =>
                student.StudentNumber.Contains(normalizedKeyword) ||
                student.Name.Contains(normalizedKeyword) ||
                student.AdministrativeClass!.Name.Contains(normalizedKeyword) ||
                student.AdministrativeClass.Major!.Name.Contains(normalizedKeyword));
        if (normalizedProgress == "Pending")
            students = students.Where(student => records.Any(record =>
                record.StudentId == student.Id &&
                record.GraduationClearanceItem!.IsRequired &&
                record.Status == GraduationClearanceRecordStatus.Pending));
        else if (normalizedProgress == "Completed")
            students = students.Where(student => !records.Any(record =>
                record.StudentId == student.Id &&
                record.GraduationClearanceItem!.IsRequired &&
                record.Status == GraduationClearanceRecordStatus.Pending));

        var total = await students.CountAsync(token);
        if (after is not null)
            students = students.Where(student => string.Compare(student.StudentNumber, after.StudentNumber) > 0 ||
                (student.StudentNumber == after.StudentNumber && student.Id.CompareTo(after.Id) > 0));
        var studentRows = await students
            .OrderBy(student => student.StudentNumber).ThenBy(student => student.Id)
            .Take(pageSize + 1)
            .Select(student => new
            {
                student.Id,
                student.StudentNumber,
                student.Name,
                ClassName = student.AdministrativeClass!.Name,
                MajorName = student.AdministrativeClass.Major!.Name
            }).ToListAsync(token);
        var hasMore = studentRows.Count > pageSize;
        var studentPage = studentRows.Take(pageSize).ToArray();
        var studentIds = studentPage.Select(student => student.Id).ToArray();
        var pageRecords = await records
            .WhereIn(studentIds, x => x.StudentId)
            .OrderBy(x => x.Student!.StudentNumber)
            .ThenBy(x => x.GraduationClearanceItem!.SortOrder)
            .Select(x => new
            {
                x.Id, x.StudentId, x.Student!.StudentNumber, x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name,
                MajorName = x.Student.AdministrativeClass.Major!.Name,
                CollegeName = x.Student.AdministrativeClass.Major.College!.Name,
                ItemId = x.GraduationClearanceItemId,
                ItemName = x.GraduationClearanceItem!.Name,
                x.GraduationClearanceItem.ResponsibleUnit,
                x.GraduationClearanceItem.ResponsibleRole,
                x.GraduationClearanceItem.IsRequired,
                x.Status, x.Notes, x.CompletedAt
            }).ToListAsync(token);
        var recordsByStudent = pageRecords
            .GroupBy(record => record.StudentId)
            .ToDictionary(group => group.Key, group => group.ToList());
        var studentItems = studentPage.Select(student => new
        {
            StudentId = student.Id,
            student.StudentNumber,
            student.Name,
            student.ClassName,
            student.MajorName,
            Records = recordsByStudent.GetValueOrDefault(student.Id) ?? []
        }).ToList();
        return GraduationResult.Found(new
        {
            batch.Id, batch.Name, batch.GraduationYear, batch.Status,
            batch.Notes, batch.ClosedAt, batch.CreatedAt, batch.Items,
            StudentCount = summary?.StudentCount ?? 0,
            RecordCount = summary?.RecordCount ?? 0,
            CompletedCount = summary?.CompletedCount ?? 0,
            Students = new
            {
                Items = studentItems,
                Total = total,
                PageSize = pageSize,
                HasMore = hasMore,
                NextCursor = hasMore && studentPage.LastOrDefault() is { } last
                    ? CursorToken.Encode(new GraduationClearanceStudentCursor(last.StudentNumber, last.Id)) : null
            }
        });
    }

    internal async Task<GraduationResult> GetMyClearance(CancellationToken token)
    {
        var userId = currentUserDataScope.Current.UserId;
        var batch = await db.GraduationClearanceBatches.AsNoTracking()
            .Where(x => x.Items.Any(item =>
                item.Records.Any(record => record.Student!.UserId == userId)))
            .OrderByDescending(x => x.GraduationYear)
            .ThenByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Select(x => new
            {
                x.Id, x.Name, x.GraduationYear, x.Status, x.Notes, x.ClosedAt,
                Items = db.GraduationClearanceRecords
                    .Where(record => record.Student!.UserId == userId &&
                        record.GraduationClearanceItem!.GraduationClearanceBatchId == x.Id)
                    .OrderBy(record => record.GraduationClearanceItem!.SortOrder)
                    .ThenBy(record => record.Id)
                    .Select(record => new
                    {
                        record.Id,
                        ItemName = record.GraduationClearanceItem!.Name,
                        record.GraduationClearanceItem.ResponsibleUnit,
                        record.GraduationClearanceItem.IsRequired,
                        record.Status, record.Notes, record.CompletedAt
                    }).ToList()
            }).FirstOrDefaultAsync(token);
        return GraduationResult.Found(batch);
    }
}
