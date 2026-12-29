using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.ComprehensiveAssessments.Contracts;
using static Jiaowu.Api.Modules.ComprehensiveAssessments.Application.AssessmentResult;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Modules.ComprehensiveAssessments.Application.Commands;

internal sealed class AppealCommands(AppDbContext context, AssessmentReviewAccess review,
    IStringLocalizer<SharedResource>? resources) : AssessmentCommand(context, review, resources)
{
    public async Task<AssessmentResult> CreateAppeal(ComprehensiveAssessmentAppealRequest request, CancellationToken token)
    {
        var studentId = await CurrentStudentIdAsync(token);
        if (!studentId.HasValue) return new Missing();
        var batch = await db.ComprehensiveAssessmentBatches.AsNoTracking().FirstOrDefaultAsync(x => x.Id == request.BatchId, token);
        if (batch is null || batch.Status != ComprehensiveAssessmentBatchStatus.Publicizing || batch.PublicityEndsAt < DateTime.UtcNow)
            return new Blocked(SharedResourceText.Get("Assessments.Appeal.WindowClosed"));
        if (!await db.ComprehensiveAssessmentResults.AnyAsync(x => x.ComprehensiveAssessmentBatchId == batch.Id && x.StudentId == studentId, token))
            return new Denied();
        if (request.ResultDetailId.HasValue && !await db.ComprehensiveAssessmentResultDetails.AnyAsync(x =>
                x.Id == request.ResultDetailId && x.Result!.ComprehensiveAssessmentBatchId == batch.Id &&
                x.Result.StudentId == studentId, token))
            return new Invalid(SharedResourceText.Get("Assessments.Appeal.DetailNotOwned"));
        if (await db.ComprehensiveAssessmentAppeals.AnyAsync(x => x.ComprehensiveAssessmentBatchId == batch.Id && x.StudentId == studentId && x.Status == ComprehensiveAssessmentAppealStatus.Submitted, token))
            return new Blocked(SharedResourceText.Get("Assessments.Appeal.AlreadyPending"));
        var appeal = new ComprehensiveAssessmentAppeal
        {
            ComprehensiveAssessmentBatchId = batch.Id,
            StudentId = studentId.Value,
            ComprehensiveAssessmentResultDetailId = request.ResultDetailId,
            Reason = request.Reason.Trim()
        };
        db.ComprehensiveAssessmentAppeals.Add(appeal);
        await db.SaveChangesAsync(token);
        return new Added(new { appeal.Id });
    }
}
