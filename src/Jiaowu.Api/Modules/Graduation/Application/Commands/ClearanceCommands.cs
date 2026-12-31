using Jiaowu.Api.Modules.Graduation.Contracts;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Graduation.Application.Commands;

internal sealed class ClearanceCommands(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private readonly ClearanceAccess access = new(db, currentUserDataScope);

    internal async Task<GraduationResult> Create(
        GraduationClearanceBatchRequest request,
        CancellationToken token)
    {
        var allowedRoles = new[]
        {
            SystemRoles.AcademicAdmin,
            SystemRoles.CollegeAdmin,
            SystemRoles.Counselor
        };
        if (request.Items.Count == 0)
            return GraduationResult.Invalid(SharedResourceText.Get("GraduationClearance.Messages.ClearanceItemsRequired"));
        if (request.Items.Select(x => x.Code.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase).Count() != request.Items.Count)
            return GraduationResult.Invalid(SharedResourceText.Get("GraduationClearance.Messages.DuplicateItemCode"));
        if (request.Items.Any(x => !allowedRoles.Contains(
                x.ResponsibleRole, StringComparer.OrdinalIgnoreCase)))
            return GraduationResult.Invalid(SharedResourceText.Get("GraduationClearance.Messages.InvalidResponsibleRole"));

        var batch = new GraduationClearanceBatch
        {
            Name = request.Name.Trim(),
            GraduationYear = request.GraduationYear,
            Notes = request.Notes?.Trim(),
            Items = request.Items.Select((item, index) =>
                new GraduationClearanceItem
                {
                    Code = item.Code.Trim(),
                    Name = item.Name.Trim(),
                    ResponsibleUnit = item.ResponsibleUnit.Trim(),
                    ResponsibleRole = allowedRoles.Single(role =>
                        string.Equals(role, item.ResponsibleRole, StringComparison.OrdinalIgnoreCase)),
                    IsRequired = item.IsRequired,
                    SortOrder = index + 1
                }).ToList()
        };
        db.GraduationClearanceBatches.Add(batch);
        await db.SaveChangesAsync(token);
        return new GraduationResult(GraduationStatus.Created, new { batch.Id });
    }

    internal Task<GraduationResult> Generate(Guid id, CancellationToken token) =>
        ExecuteAsync(() => GenerateAsync(id, token), token);

    private async Task<GraduationResult> GenerateAsync(Guid id, CancellationToken token)
    {
        var batch = await db.GraduationClearanceBatches
            .Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return GraduationResult.Missing();
        if (batch.Status != GraduationClearanceBatchStatus.Open)
            return GraduationResult.Conflict("GraduationClearance.Messages.ClosedCannotRegenerate");

        var studentIds = await db.GraduationAuditResults.AsNoTracking()
            .Where(x =>
                x.GraduationAuditBatch!.GraduationYear == batch.GraduationYear &&
                x.GraduationAuditBatch.Status == GraduationAuditBatchStatus.Published &&
                x.Conclusion == GraduationAuditConclusion.Eligible &&
                x.Student!.Status == StudentStatus.Graduated)
            .Select(x => x.StudentId)
            .Distinct()
            .ToListAsync(token);
        var existing = await db.GraduationClearanceRecords.AsNoTracking()
            .Where(x => x.GraduationClearanceItem!.GraduationClearanceBatchId == id)
            .Select(x => new { x.GraduationClearanceItemId, x.StudentId })
            .ToListAsync(token);
        var existingKeys = existing
            .Select(x => (x.GraduationClearanceItemId, x.StudentId))
            .ToHashSet();
        var created = 0;
        foreach (var item in batch.Items)
        foreach (var studentId in studentIds)
        {
            if (existingKeys.Contains((item.Id, studentId))) continue;
            db.GraduationClearanceRecords.Add(new GraduationClearanceRecord
            {
                GraduationClearanceItemId = item.Id,
                StudentId = studentId
            });
            created++;
        }
        return GraduationResult.Found(new { StudentCount = studentIds.Count, CreatedRecordCount = created });
    }

    internal Task<GraduationResult> UpdateRecord(
        Guid id,
        GraduationClearanceRecordRequest request,
        CancellationToken token) =>
        ExecuteAsync(() => UpdateRecordAsync(id, request, token), token);

    private async Task<GraduationResult> UpdateRecordAsync(
        Guid id,
        GraduationClearanceRecordRequest request,
        CancellationToken token)
    {
        var record = await db.GraduationClearanceRecords
            .Include(x => x.GraduationClearanceItem)
            .ThenInclude(x => x!.GraduationClearanceBatch)
            .Include(x => x.Student)
            .ThenInclude(x => x!.AdministrativeClass)
            .ThenInclude(x => x!.Major)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (record is null) return GraduationResult.Missing();
        if (!access.CanManage(record)) return new GraduationResult(GraduationStatus.Forbidden);
        if (record.GraduationClearanceItem!.GraduationClearanceBatch!.Status !=
            GraduationClearanceBatchStatus.Open)
            return GraduationResult.Conflict("GraduationClearance.Messages.ClosedCannotEdit");

        if (!Enum.IsDefined(request.Status))
            return GraduationResult.Invalid(SharedResourceText.Get("GraduationClearance.Messages.InvalidRecordStatus"));

        record.Status = request.Status;
        record.Notes = request.Notes?.Trim();
        record.CompletedAt = request.Status == GraduationClearanceRecordStatus.Pending
            ? null
            : DateTime.UtcNow;
        record.CompletedByUserId =
            request.Status == GraduationClearanceRecordStatus.Pending
                ? null
                : currentUserDataScope.Current.UserId;
        return new GraduationResult(GraduationStatus.Saved);
    }

    internal Task<GraduationResult> Close(Guid id, CancellationToken token) =>
        ExecuteAsync(() => CloseAsync(id, token), token);

    private async Task<GraduationResult> CloseAsync(Guid id, CancellationToken token)
    {
        var batch = await db.GraduationClearanceBatches
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return GraduationResult.Missing();
        if (batch.Status != GraduationClearanceBatchStatus.Open)
            return GraduationResult.Conflict("GraduationClearance.Messages.AlreadyClosed");
        var hasIncompleteRequiredItem = await db.GraduationClearanceRecords
            .AnyAsync(record =>
                record.GraduationClearanceItem!.GraduationClearanceBatchId == id &&
                record.GraduationClearanceItem.IsRequired &&
                record.Status == GraduationClearanceRecordStatus.Pending,
                token);
        if (hasIncompleteRequiredItem)
            return GraduationResult.Conflict("GraduationClearance.Messages.RequiredItemsIncomplete");
        batch.Status = GraduationClearanceBatchStatus.Closed;
        batch.ClosedAt = DateTime.UtcNow;
        return new GraduationResult(GraduationStatus.Saved);
    }

    private Task<GraduationResult> ExecuteAsync(Func<Task<GraduationResult>> change, CancellationToken token) =>
        CommandTransaction.ExecuteAsync(db, change,
            result => result.Status is GraduationStatus.Found or GraduationStatus.Saved,
            null, token);
}
