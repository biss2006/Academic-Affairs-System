using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

// The caller owns authorization and the transaction. Stage the decision and notices without saving early.
internal sealed class ApprovalReviewWriter(AppDbContext db, Guid reviewer)
{
    public void Record(ICourseApproval request, bool approved, string? comment)
    {
        var type = request switch
        {
            CourseExemption => "CourseExemption",
            DeferredExam => "DeferredExam",
            CourseSubstitution => "CourseSubstitution",
            _ => throw new InvalidOperationException()
        };
        var decision = AddEvent(type, request.Id, approved, comment);
        request.Status = approved ? ApprovalStatus.Approved : ApprovalStatus.Rejected;
        request.ReviewComment = decision.Comment;
        request.ReviewedAt = decision.ReviewedAt;
        request.ReviewedByUserId = decision.ReviewerUserId;
    }

    public void Record(GradeModification change, bool approved, string? comment = null)
    {
        var college = change.Status switch
        {
            GradeModificationStatus.TeacherSubmitted => true,
            GradeModificationStatus.CollegeApproved => false,
            _ => throw new InvalidOperationException("A completed grade change cannot be reviewed.")
        };
        var decision = AddEvent("GradeModification", change.Id, approved, comment, college ? "college" : "final");
        if (college)
        {
            change.CollegeReviewedAt = decision.ReviewedAt;
            change.CollegeReviewedByUserId = decision.ReviewerUserId;
        }
        else
        {
            change.FinalReviewedAt = decision.ReviewedAt;
            change.FinalReviewedByUserId = decision.ReviewerUserId;
        }
        if (!approved) change.ReviewComment = decision.Comment;
        change.Status = !approved ? GradeModificationStatus.Rejected
            : college ? GradeModificationStatus.CollegeApproved : GradeModificationStatus.Approved;
    }

    private ApprovalReviewEvent AddEvent(string type, Guid id, bool approved, string? comment, string? stage = null)
    {
        var decision = new ApprovalReviewEvent
        {
            Type = type, ApprovalId = id, ReviewerUserId = reviewer, ReviewedAt = DateTime.UtcNow,
            Stage = stage, Approved = approved, Comment = comment?.Trim()
        };
        db.ApprovalReviewEvents.Add(decision);
        return decision;
    }

    public void Notify(Guid userId, NotificationText title, NotificationText content, string link, NotificationCategory category) =>
        db.Notifications.Add(NotificationText.Create(userId, title, content, link, category));

    public static NotificationText RejectionDetail(string? comment,
        string fallback = "Notifications.Templates.Approvals.GradeChangeRejectedDetail") =>
        string.IsNullOrWhiteSpace(comment) ? NotificationText.Resource(fallback) : comment;
}
