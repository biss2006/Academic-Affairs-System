using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.Approvals.Application.Commands;

internal sealed partial class ApprovalReviewWriter
{
    public void Record(AttendanceRecord record, bool approved, string? comment)
    {
        var decision = AddEvent("AttendanceAppeal", record.StudentId, approved, comment);
        decision.SecondaryId = record.AttendanceSheetId;
        record.AppealStatus = approved ? AttendanceAppealStatus.Approved : AttendanceAppealStatus.Rejected;
        record.AppealReviewComment = decision.Comment;
        record.AppealReviewedAt = decision.ReviewedAt;
        record.AppealReviewedByUserId = decision.ReviewerUserId;
        if (approved) record.Status = AttendanceStatus.Excused;
    }

    public void Record(GradeAppeal appeal, GradeModification? modification, string response)
    {
        var decision = AddEvent("GradeAppeal", appeal.Id, modification is not null, response);
        appeal.TeacherResponse = decision.Comment;
        appeal.ReviewedAt = decision.ReviewedAt;
        appeal.ReviewedByUserId = decision.ReviewerUserId;
        if (modification is not null) appeal.GradeModification = modification;
        appeal.Status = modification is null ? GradeAppealStatus.Rejected : GradeAppealStatus.ModificationPending;
    }

    public void Record(ExperimentGradeSheet sheet, bool approved, string? comment)
    {
        var decision = AddEvent("ExperimentGradeSheet", sheet.Id, approved, comment);
        sheet.Status = approved ? ExperimentGradeSheetStatus.Approved : ExperimentGradeSheetStatus.Returned;
        sheet.ReviewedAt = decision.ReviewedAt;
        sheet.ReviewedByUserId = decision.ReviewerUserId;
        sheet.ReviewComment = decision.Comment;
    }

    public void Record(CampusRegistrationApplication application, bool approved, string? comment, bool atCapacity)
    {
        var decision = AddEvent("CampusRegistration", application.Id, approved, comment);
        application.ReviewedByUserId = decision.ReviewerUserId;
        application.ReviewedAt = decision.ReviewedAt;
        application.ReviewComment = decision.Comment;
        application.Status = !approved ? CampusRegistrationApplicationStatus.Rejected
            : atCapacity ? CampusRegistrationApplicationStatus.Waitlisted
            : CampusRegistrationApplicationStatus.PendingPayment;
    }
}
