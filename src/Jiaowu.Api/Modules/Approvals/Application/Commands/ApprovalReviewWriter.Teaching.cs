using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal sealed partial class ApprovalReviewWriter
{
    public void Record(CourseAdjustment item, bool approved, string? comment)
    {
        var decision = AddEvent("CourseAdjustment", item.Id, approved, comment);
        item.Status = approved ? CourseAdjustmentStatus.Approved : CourseAdjustmentStatus.Rejected;
        item.ReviewedByUserId = decision.ReviewerUserId;
        item.ReviewedAt = decision.ReviewedAt;
        item.ReviewComment = decision.Comment;
    }

    public void Record(ClassroomReservation item, bool approved, string? comment)
    {
        var decision = AddEvent("ClassroomReservation", item.Id, approved, comment);
        item.Status = approved ? ClassroomReservationStatus.Approved : ClassroomReservationStatus.Rejected;
        item.ReviewedByUserId = decision.ReviewerUserId;
        item.ReviewedAt = decision.ReviewedAt;
        item.ReviewComment = decision.Comment;
        item.UpdatedAt = decision.ReviewedAt;
    }

    public void Record(TeacherCourseApplication item, bool approved, string? comment)
    {
        var decision = AddEvent("TeacherCourseApplication", item.Id, approved, comment);
        item.Status = approved ? TeacherCourseApplicationStatus.Approved : TeacherCourseApplicationStatus.Rejected;
        item.ReviewedByUserId = decision.ReviewerUserId;
        item.ReviewedAt = decision.ReviewedAt;
        item.ReviewComment = decision.Comment;
    }

    public void Record(ComprehensiveAssessmentAppeal item, bool approved, string? comment)
    {
        var decision = AddEvent("AssessmentAppeal", item.Id, approved, comment);
        item.Status = approved ? ComprehensiveAssessmentAppealStatus.Approved : ComprehensiveAssessmentAppealStatus.Rejected;
        item.ReviewedByUserId = decision.ReviewerUserId;
        item.ReviewedAt = decision.ReviewedAt;
        item.ReviewComment = decision.Comment;
        if (approved)
        {
            item.Batch!.CalculationStatus = ComprehensiveAssessmentCalculationStatus.NotStarted;
            item.Batch.CalculationError = null;
        }
    }

    public void Record(ComprehensiveAssessmentDeclaration item, bool approved, string? comment, decimal? approvedScore)
    {
        var counselor = item.Status == ComprehensiveAssessmentDeclarationStatus.Submitted;
        var decision = AddEvent("AssessmentDeclaration", item.Id, approved, comment, counselor ? "counselor" : "college");
        if (counselor)
        {
            item.CounselorReviewedByUserId = decision.ReviewerUserId;
            item.CounselorReviewedAt = decision.ReviewedAt;
            item.CounselorComment = decision.Comment;
            item.Status = approved ? ComprehensiveAssessmentDeclarationStatus.CounselorApproved : ComprehensiveAssessmentDeclarationStatus.Rejected;
            return;
        }

        item.CollegeReviewedByUserId = decision.ReviewerUserId;
        item.CollegeReviewedAt = decision.ReviewedAt;
        item.CollegeComment = decision.Comment;
        item.ApprovedScore = approved ? approvedScore ?? item.ClaimedScore : null;
        item.Status = approved ? ComprehensiveAssessmentDeclarationStatus.Approved : ComprehensiveAssessmentDeclarationStatus.Rejected;
    }
}
