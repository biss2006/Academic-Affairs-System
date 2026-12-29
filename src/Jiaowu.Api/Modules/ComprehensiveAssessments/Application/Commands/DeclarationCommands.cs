using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Contracts;
using static Jiaowu.Api.Modules.ComprehensiveAssessments.Application.AssessmentResult;
using Microsoft.Extensions.Localization;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Domain;
using Jiaowu.Api.Infrastructure.Attachments;

namespace Jiaowu.Api.Modules.ComprehensiveAssessments.Application.Commands;

internal sealed class DeclarationCommands(AppDbContext context, AssessmentReviewAccess review,
    IStringLocalizer<SharedResource>? resources) : AssessmentCommand(context, review, resources)
{
    public async Task<AssessmentResult> CreateDeclarationCore(ComprehensiveAssessmentDeclarationRequest request,
        IReadOnlyList<IFormFile>? files, PreparedApprovalAttachments? upload, CancellationToken token)
    {
        await using var prepared = upload;
        var studentId = await CurrentStudentIdAsync(token);
        if (!studentId.HasValue) return new Missing();
        var requestError = ValidateDeclaration(request, files?.Count > 0);
        if (requestError is not null) return new Invalid(requestError);
        var rule = await db.ComprehensiveAssessmentRules.AsNoTracking().Include(x => x.Dimension).Include(x => x.Scheme)
            .FirstOrDefaultAsync(x => x.Id == request.RuleId, token);
        var batch = await db.ComprehensiveAssessmentBatches.Include(x => x.ScheduleNodes)
            .FirstOrDefaultAsync(x => x.Id == request.BatchId, token);
        if (batch is null || rule is null || rule.ComprehensiveAssessmentSchemeId != batch.ComprehensiveAssessmentSchemeId)
            return new Invalid(SharedResourceText.Get("Assessments.Declaration.InvalidBatchOrRule"));
        if (!AssessmentRules.IsDeclarationWindowOpen(batch, DateTime.UtcNow)) return new Blocked(SharedResourceText.Get("Assessments.Declaration.WindowClosed"));
        if (!await StudentBelongsToBatch(studentId.Value, batch, token)) return new Denied();
        if (await db.ComprehensiveAssessmentDeclarations.AnyAsync(x =>
                x.ComprehensiveAssessmentBatchId == batch.Id && x.StudentId == studentId &&
                x.ComprehensiveAssessmentRuleId == rule.Id && x.Title == request.Title.Trim() &&
                x.OccurredOn == request.OccurredOn &&
                x.Status != ComprehensiveAssessmentDeclarationStatus.Rejected &&
                x.Status != ComprehensiveAssessmentDeclarationStatus.Withdrawn, token))
            return new Blocked(SharedResourceText.Get("Assessments.Declaration.Duplicate"));
        var declaration = new ComprehensiveAssessmentDeclaration
        {
            ComprehensiveAssessmentBatchId = batch.Id,
            StudentId = studentId.Value,
            ComprehensiveAssessmentDimensionId = rule.ComprehensiveAssessmentDimensionId,
            ComprehensiveAssessmentRuleId = rule.Id,
            Title = request.Title.Trim(),
            Category = rule.Category,
            Level = rule.Level,
            OccurredOn = request.OccurredOn,
            EvidenceDescription = request.EvidenceDescription?.Trim(),
            EvidenceUrl = request.EvidenceUrl?.Trim(),
            ClaimedScore = rule.Score
        };
        if (prepared is not null && files is not null)
        {
            var error = await prepared.PrepareAsync(db, "AssessmentDeclaration", declaration.Id, AssessmentScope.UserId, files, token);
            if (error is not null) return new UploadError(new { message = error });
        }
        db.ComprehensiveAssessmentDeclarations.Add(declaration);
        prepared?.MarkSaveStarted();
        await db.SaveChangesAsync(token);
        prepared?.MarkSaved();
        return new Added(new { declaration.Id });
    }

    public async Task<AssessmentResult> UpdateDeclarationCore(Guid id, ComprehensiveAssessmentDeclarationRequest request,
        IReadOnlyList<IFormFile>? files, PreparedApprovalAttachments? upload, CancellationToken token)
    {
        await using var prepared = upload;
        var studentId = await CurrentStudentIdAsync(token);
        if (!studentId.HasValue) return new Missing();
        var item = await db.ComprehensiveAssessmentDeclarations.Include(x => x.Batch).ThenInclude(x => x!.ScheduleNodes)
            .FirstOrDefaultAsync(x => x.Id == id && x.StudentId == studentId, token);
        if (item is null) return new Missing();
        var existingCount = await db.ApprovalAttachments.AsNoTracking().CountAsync(x => x.ApprovalType == "AssessmentDeclaration" && x.ApprovalId == id, token);
        var requestError = ValidateDeclaration(request, existingCount > 0 || files?.Count > 0);
        if (requestError is not null) return new Invalid(requestError);
        var itemBatch = item.Batch!;
        if (!AssessmentRules.IsDeclarationWindowOpen(itemBatch, DateTime.UtcNow) ||
            item.Status is not (ComprehensiveAssessmentDeclarationStatus.Draft or ComprehensiveAssessmentDeclarationStatus.Rejected))
            return new Blocked(SharedResourceText.Get("Assessments.Declaration.EditableOnlyDuringCollection"));
        if (request.BatchId != item.ComprehensiveAssessmentBatchId)
            return new Invalid(SharedResourceText.Get("Assessments.Declaration.CannotMoveBetweenBatches"));
        var rule = await db.ComprehensiveAssessmentRules.AsNoTracking().FirstOrDefaultAsync(x =>
            x.Id == request.RuleId &&
            x.ComprehensiveAssessmentSchemeId == itemBatch.ComprehensiveAssessmentSchemeId, token);
        if (rule is null) return new Invalid(SharedResourceText.Get("Assessments.Declaration.InvalidRule"));
        if (await db.ComprehensiveAssessmentDeclarations.AnyAsync(x =>
                x.Id != id && x.ComprehensiveAssessmentBatchId == item.ComprehensiveAssessmentBatchId &&
                x.StudentId == studentId && x.ComprehensiveAssessmentRuleId == rule.Id &&
                x.Title == request.Title.Trim() && x.OccurredOn == request.OccurredOn &&
                x.Status != ComprehensiveAssessmentDeclarationStatus.Rejected &&
                x.Status != ComprehensiveAssessmentDeclarationStatus.Withdrawn, token))
            return new Blocked(SharedResourceText.Get("Assessments.Declaration.Duplicate"));

        if (prepared is not null && files is not null)
        {
            var error = await prepared.PrepareAsync(db, "AssessmentDeclaration", item.Id, AssessmentScope.UserId, files, token, existingCount);
            if (error is not null) return new UploadError(new { message = error });
        }

        item.ComprehensiveAssessmentDimensionId = rule.ComprehensiveAssessmentDimensionId;
        item.ComprehensiveAssessmentRuleId = rule.Id;
        item.Title = request.Title.Trim();
        item.Category = rule.Category;
        item.Level = rule.Level;
        item.OccurredOn = request.OccurredOn;
        item.EvidenceDescription = request.EvidenceDescription?.Trim();
        item.EvidenceUrl = request.EvidenceUrl?.Trim();
        item.ClaimedScore = rule.Score;
        item.ApprovedScore = null;
        item.Status = ComprehensiveAssessmentDeclarationStatus.Draft;
        item.SubmittedAt = null;
        item.CounselorReviewedByUserId = null;
        item.CounselorReviewedAt = null;
        item.CounselorComment = null;
        item.CollegeReviewedByUserId = null;
        item.CollegeReviewedAt = null;
        item.CollegeComment = null;
        item.UpdatedAt = DateTime.UtcNow;
        prepared?.MarkSaveStarted();
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { return new Changed(new { message = SharedResourceText.Get("ComprehensiveAssessments.Messages.DeclarationChanged") }); }
        prepared?.MarkSaved();
        return new Saved();
    }

    public async Task<AssessmentResult> DeleteDeclaration(Guid id, Func<IReadOnlyList<ApprovalAttachment>, Task> cleanup, CancellationToken token)
    {
        var studentId = await CurrentStudentIdAsync(token);
        var item = await db.ComprehensiveAssessmentDeclarations.Include(x => x.Batch).ThenInclude(x => x!.ScheduleNodes)
            .FirstOrDefaultAsync(x => x.Id == id && x.StudentId == studentId, token);
        if (item is null) return new Missing();
        if (!AssessmentRules.IsDeclarationWindowOpen(item.Batch!, DateTime.UtcNow) ||
            item.Status != ComprehensiveAssessmentDeclarationStatus.Draft)
            return new Blocked(SharedResourceText.Get("Assessments.Declaration.DeleteDraftDuringCollection"));
        if (await db.ApprovalReviewEvents.AnyAsync(x => x.Type == "AssessmentDeclaration" && x.ApprovalId == id, token))
            return new Blocked(SharedResourceText.Get("ComprehensiveAssessments.Messages.ReviewedDeclarationCannotDelete"));
        var attachments = await db.ApprovalAttachments.Where(x => x.ApprovalType == "AssessmentDeclaration" && x.ApprovalId == id).ToListAsync(token);
        db.ApprovalAttachments.RemoveRange(attachments);
        db.ComprehensiveAssessmentDeclarations.Remove(item);
        await db.SaveChangesAsync(token);
        if (attachments.Count > 0) await cleanup(attachments);
        return new Saved();
    }

    public async Task<AssessmentResult> WithdrawDeclaration(Guid id, CancellationToken token)
    {
        var studentId = await CurrentStudentIdAsync(token);
        var item = await db.ComprehensiveAssessmentDeclarations.Include(x => x.Batch).ThenInclude(x => x!.ScheduleNodes)
            .FirstOrDefaultAsync(x => x.Id == id && x.StudentId == studentId, token);
        if (item is null) return new Missing();
        if (!AssessmentRules.IsDeclarationWindowOpen(item.Batch!, DateTime.UtcNow) ||
            item.Status != ComprehensiveAssessmentDeclarationStatus.Submitted)
            return new Blocked(SharedResourceText.Get("Assessments.Declaration.WithdrawUnreviewedDuringCollection"));
        item.Status = ComprehensiveAssessmentDeclarationStatus.Withdrawn;
        await db.SaveChangesAsync(token);
        return new Saved();
    }

    public async Task<AssessmentResult> SubmitDeclaration(Guid id, CancellationToken token)
    {
        var studentId = await CurrentStudentIdAsync(token);
        var item = await db.ComprehensiveAssessmentDeclarations.Include(x => x.Batch).ThenInclude(x => x!.ScheduleNodes)
            .FirstOrDefaultAsync(x => x.Id == id && x.StudentId == studentId, token);
        if (item is null) return new Missing();
        if (!AssessmentRules.IsDeclarationWindowOpen(item.Batch!, DateTime.UtcNow) || item.Status != ComprehensiveAssessmentDeclarationStatus.Draft)
            return new Blocked(SharedResourceText.Get("Assessments.Declaration.CannotSubmit"));
        item.Status = ComprehensiveAssessmentDeclarationStatus.Submitted;
        item.SubmittedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(token);
        return new Saved();
    }

    private string? ValidateDeclaration(ComprehensiveAssessmentDeclarationRequest request, bool hasAttachments = false)
    {
        if (string.IsNullOrWhiteSpace(request.Title)) return SharedResourceText.Get(localizer, "Assessments.Declaration.TitleRequired");
        if (request.OccurredOn == default) return SharedResourceText.Get(localizer, "Assessments.Declaration.DateRequired");
        if (!hasAttachments && string.IsNullOrWhiteSpace(request.EvidenceDescription) && string.IsNullOrWhiteSpace(request.EvidenceUrl))
            return SharedResourceText.Get(localizer, "Assessments.Declaration.EvidenceRequired");
        if (!string.IsNullOrWhiteSpace(request.EvidenceUrl) &&
            (!Uri.TryCreate(request.EvidenceUrl.Trim(), UriKind.Absolute, out var uri) ||
             uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return SharedResourceText.Get(localizer, "Assessments.Declaration.EvidenceUrlInvalid");
        return null;
    }
}
