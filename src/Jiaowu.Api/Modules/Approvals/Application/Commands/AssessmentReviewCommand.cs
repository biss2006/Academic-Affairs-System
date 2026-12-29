using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal sealed class AssessmentReviewCommand(AppDbContext db, AssessmentReviewAccess access)
{
    public Task<ApprovalCommandResult> ReviewDeclarationAsync(
        Guid id, bool approved, decimal? approvedScore, string? comment, CancellationToken ct) =>
        ApprovalCommandTransaction.ExecuteAsync(db, async () =>
        {
            var target = await access.PendingDeclarations().Where(x => x.Id == id)
                .Select(x => new { Declaration = x, x.Dimension!.MaxScore })
                .FirstOrDefaultAsync(ct);
            if (target is null) return new ApprovalCommandResult(ApprovalCommandStatus.Missing);
            if (!approved && string.IsNullOrWhiteSpace(comment))
                return ApprovalCommandResult.Invalid(SharedResourceText.Get("Assessments.Review.CommentRequired"));
            var item = target.Declaration;
            if (item.Status == ComprehensiveAssessmentDeclarationStatus.CounselorApproved && approved &&
                Math.Abs(approvedScore ?? item.ClaimedScore) > target.MaxScore)
                return ApprovalCommandResult.Invalid(SharedResourceText.Get("Assessments.Review.ScoreExceedsDimensionMaximum"));

            new ApprovalReviewWriter(db, access.Current.UserId).Record(item, approved, comment, approvedScore);
            return new ApprovalCommandResult(ApprovalCommandStatus.Updated);
        }, ct);

    public Task<ApprovalCommandResult> ReviewAppealAsync(
        Guid id, bool approved, string comment, CancellationToken ct) =>
        ApprovalCommandTransaction.ExecuteAsync(db, async () =>
        {
            var query = access.ReviewableAppeals();
            if (approved) query = query.Include(x => x.Batch);
            var item = await query.FirstOrDefaultAsync(x => x.Id == id, ct);
            if (item is null) return new ApprovalCommandResult(ApprovalCommandStatus.Missing);
            if (item.Status != ComprehensiveAssessmentAppealStatus.Submitted)
                return ApprovalCommandResult.Conflict(SharedResourceText.Get("Assessments.Appeal.AlreadyReviewed"));

            new ApprovalReviewWriter(db, access.Current.UserId).Record(item, approved, comment);
            return new ApprovalCommandResult(ApprovalCommandStatus.Updated);
        }, ct);
}
