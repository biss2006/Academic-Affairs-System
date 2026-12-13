using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Localization;

namespace Jiaowu.Api.Modules.Approvals.Application.Queries;

internal static class ApprovalLabels
{
    public static string StatusChange(StudentStatusChangeType t)
    {
        var key = t switch { StudentStatusChangeType.Suspension => "ApprovalForms.Types.Status.Suspension", StudentStatusChangeType.Resumption => "ApprovalForms.Types.Status.Resumption", StudentStatusChangeType.Withdrawal => "ApprovalForms.Types.Status.Withdrawal", StudentStatusChangeType.Enlistment => "ApprovalForms.Types.Status.Enlistment", StudentStatusChangeType.Demotion => "ApprovalForms.Types.Status.Demotion", StudentStatusChangeType.ClassTransfer => "ApprovalForms.Types.Status.ClassTransfer", StudentStatusChangeType.MajorTransfer => "ApprovalForms.Types.Status.MajorTransfer", StudentStatusChangeType.DataCorrection => "ApprovalForms.Types.Status.DataCorrection", _ => "ApprovalForms.Types.Status.Other" };
        return SharedResourceText.Get(key);
    }
    public static string Adjustment(CourseAdjustmentType t)
    {
        var key = t switch { CourseAdjustmentType.Reschedule => "ApprovalForms.Types.Adjustment.Reschedule", CourseAdjustmentType.Cancel => "ApprovalForms.Types.Adjustment.Cancel", CourseAdjustmentType.Makeup => "ApprovalForms.Types.Adjustment.Makeup", CourseAdjustmentType.Substitute => "ApprovalForms.Types.Adjustment.Substitute", _ => "ApprovalForms.Types.Adjustment.Other" };
        return SharedResourceText.Get(key);
    }
}
