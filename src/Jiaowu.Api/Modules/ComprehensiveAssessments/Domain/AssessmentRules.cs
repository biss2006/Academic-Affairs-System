using Jiaowu.Api.Domain.Academic;

namespace Jiaowu.Api.Modules.ComprehensiveAssessments.Domain;

internal static class AssessmentRules
{
    internal static bool CanTransition(ComprehensiveAssessmentBatchStatus current, ComprehensiveAssessmentBatchStatus next) =>
        current switch
        {
            ComprehensiveAssessmentBatchStatus.Draft => next == ComprehensiveAssessmentBatchStatus.Collecting,
            ComprehensiveAssessmentBatchStatus.Collecting => next == ComprehensiveAssessmentBatchStatus.Reviewing,
            _ => false
        };

    internal static bool CanPublicize(ComprehensiveAssessmentBatchStatus status) =>
        status is ComprehensiveAssessmentBatchStatus.Reviewing or ComprehensiveAssessmentBatchStatus.Publicizing
            or ComprehensiveAssessmentBatchStatus.Published;

    internal static bool IsDeclarationWindowOpen(ComprehensiveAssessmentBatch batch, DateTime now)
    {
        var open = batch.ScheduleNodes.FirstOrDefault(x =>
            x.NodeType == ComprehensiveAssessmentScheduleNodeType.DeclarationOpen)?.ScheduledAt;
        var close = batch.ScheduleNodes.FirstOrDefault(x =>
            x.NodeType == ComprehensiveAssessmentScheduleNodeType.DeclarationClose)?.ScheduledAt;
        if (open.HasValue || close.HasValue)
            return (!open.HasValue || now >= open.Value) && (!close.HasValue || now <= close.Value);
        return batch.Status == ComprehensiveAssessmentBatchStatus.Collecting;
    }
}
