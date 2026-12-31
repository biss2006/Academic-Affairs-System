using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Warnings.Contracts;

namespace Jiaowu.Api.Modules.Warnings.Application.Commands;

internal sealed class WarningCommands(AppDbContext db, WarningAccess access)
{
    internal async Task<WarningResult> SaveRules(Guid academicTermId, List<WarningRuleDto> rules, CancellationToken ct)
    {
        if (rules.Any(x => !Enum.IsDefined(x.Type)))
            return new WarningResult.BadRule(SharedResourceText.Get("Warnings.Messages.InvalidWarningType"));
        if (rules.GroupBy(x => x.Type).Any(group => group.Count() > 1))
            return new WarningResult.BadRule(SharedResourceText.Get("Warnings.Messages.DuplicateWarningType"));
        if (rules.Any(x => x.CheckDayOfWeek is < 0 or > 7 || x.CheckHour is < 0 or > 23 || x.CheckMinute is < 0 or > 59))
            return new WarningResult.BadRule(SharedResourceText.Get("Warnings.Messages.InvalidDetectionTime"));

        var existing = await db.WarningRules.Where(x => x.AcademicTermId == academicTermId).ToListAsync(ct);
        var incomingTypes = rules.Select(x => x.Type).ToHashSet();
        db.WarningRules.RemoveRange(existing.Where(x => !incomingTypes.Contains(x.Type)));
        foreach (var r in rules)
        {
            var entity = existing.FirstOrDefault(x => x.Type == r.Type);
            if (entity is null)
            {
                entity = new WarningRule
                {
                    AcademicTermId = academicTermId,
                    Type = r.Type,
                    Name = r.Name.Trim()
                };
                db.WarningRules.Add(entity);
            }

            entity.Name = r.Name.Trim();
            entity.Threshold = r.Threshold;
            entity.IsEnabled = r.IsEnabled;
            entity.NotifyStudent = r.NotifyStudent;
            entity.NotifyCounselor = r.NotifyCounselor;
            entity.Description = r.Description?.Trim();
            entity.AutoCheckEnabled = r.AutoCheckEnabled;
            entity.CheckDayOfWeek = r.CheckDayOfWeek == 0 ? null : r.CheckDayOfWeek;
            entity.CheckHour = r.CheckHour;
            entity.CheckMinute = r.CheckMinute;
        }
        await db.SaveChangesAsync(ct);
        return new WarningResult.Saved();
    }

    internal async Task<WarningResult> Acknowledge(Guid id, AckBody body, CancellationToken ct)
    {
        var sid = await access.GetStudentIdAsync(ct);
        if (sid is null) return new WarningResult.Unlinked();
        var w = await db.WarningRecords.FirstOrDefaultAsync(x => x.Id == id && x.StudentId == sid, ct);
        if (w is null) return new WarningResult.Missing();
        if (w.Status != WarningStatus.Active) return new WarningResult.Conflict(SharedResourceText.Get("Warnings.Messages.AlreadyHandled"));
        w.Status = WarningStatus.Acknowledged;
        w.AcknowledgedAt = DateTime.UtcNow;
        w.AcknowledgeComment = body.Comment?.Trim();
        await db.SaveChangesAsync(ct);
        return new WarningResult.Saved();
    }

    internal async Task<WarningResult> UpdateRiskCase(Guid id, UpdateAcademicRiskCaseBody body, CancellationToken ct)
    {
        var item = await db.AcademicRiskCases.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return new WarningResult.Missing();
        if (!access.CanAccessRiskCase(item)) return new WarningResult.Denied();
        if (!Enum.IsDefined(body.Status)) return new WarningResult.Invalid(SharedResourceText.Get("Warnings.Messages.InvalidResolutionStatus"));
        if (body.FollowUpDueDate < DateOnly.FromDateTime(item.CreatedAt))
            return new WarningResult.Invalid(SharedResourceText.Get("Warnings.Messages.FollowUpDueBeforeCreation"));
        if (body.ReviewDate.HasValue && body.ReviewDate < body.FollowUpDueDate)
            return new WarningResult.Invalid(SharedResourceText.Get("Warnings.Messages.ReviewBeforeFollowUpDue"));
        item.FollowUpDueDate = body.FollowUpDueDate;
        item.ReviewDate = body.ReviewDate;
        item.Status = body.Status;
        item.TaskCompletedAt = body.Status is AcademicRiskCaseStatus.PendingReview or AcademicRiskCaseStatus.Closed
            ? item.TaskCompletedAt ?? DateTime.UtcNow : null;
        await db.SaveChangesAsync(ct);
        return new WarningResult.Saved();
    }

    internal async Task<WarningResult> AddRiskCaseEntry(Guid id, CreateAcademicRiskCaseEntryBody body, CancellationToken ct)
    {
        var item = await db.AcademicRiskCases.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) return new WarningResult.Missing();
        if (!access.CanAccessRiskCase(item)) return new WarningResult.Denied();
        if (!Enum.IsDefined(body.Type)) return new WarningResult.Invalid(SharedResourceText.Get("Warnings.Messages.InvalidRecordCategory"));
        if (string.IsNullOrWhiteSpace(body.Content)) return new WarningResult.Invalid(SharedResourceText.Get("Warnings.Messages.RecordContentRequired"));
        db.AcademicRiskCaseEntries.Add(new AcademicRiskCaseEntry
        {
            AcademicRiskCaseId = id, Type = body.Type, Content = body.Content.Trim(),
            OccurredAt = body.OccurredAt ?? DateTime.UtcNow, RecordedByUserId = access.UserId
        });
        if (item.Status == AcademicRiskCaseStatus.PendingFollowUp) item.Status = AcademicRiskCaseStatus.InProgress;
        await db.SaveChangesAsync(ct);
        return new WarningResult.Saved();
    }
}
