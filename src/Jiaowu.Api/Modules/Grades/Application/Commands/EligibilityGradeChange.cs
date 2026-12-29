using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Grades.Domain;
using Jiaowu.Api.Modules.Grades.Contracts;

namespace Jiaowu.Api.Modules.Grades.Application.Commands;

internal sealed class EligibilityGradeChange(AppDbContext db) : IEligibilityGradeChange
{
    public async Task<string?> ApplyAsync(ExamEligibilityDecision decision, bool cancelled, CancellationToken ct)
    {
        var taskId = decision.TeachingTaskId;
        var studentId = decision.StudentId;
        if (cancelled && await db.GradeRecords.AnyAsync(x => x.StudentId == studentId &&
            x.GradeSheet!.TeachingTaskId == taskId && (x.PublishedAt != null || x.GradeSheet.Status != GradeSheetStatus.Draft && x.GradeSheet.Status != GradeSheetStatus.Returned || x.ScoreSubmissions.Any()), ct))
            return "Attendance.Messages.SubmittedGradeBlocksDisqualification";
        var grade = await db.GradeRecords.Include(x => x.ItemScores).Include(x => x.GradeSheet).ThenInclude(x => x!.Items)
            .FirstOrDefaultAsync(x => x.StudentId == studentId && x.GradeSheet!.TeachingTaskId == taskId, ct);
        if (grade is not null)
        {
            if (grade.GradeSheet!.Status is not (GradeSheetStatus.Draft or GradeSheetStatus.Returned) ||
                await db.Set<GradeScoreSubmission>().AnyAsync(x => x.GradeRecordId == grade.Id, ct))
                return "Attendance.Messages.SubmittedGradeBlocksEligibilityChange";
            if (cancelled)
            {
                if (grade.ExamStatus != GradeExamStatus.Disqualified)
                {
                    decision.PreviousExamStatus = grade.ExamStatus;
                    decision.PreviousGradeResult = grade.Result;
                }
                grade.ExamStatus = GradeExamStatus.Disqualified;
                grade.TotalScore = null; grade.GradePoint = null; grade.IsPassed = null; grade.Result = null;
            }
            else if (grade.ExamStatus == GradeExamStatus.Disqualified)
            {
                var previous = decision.PreviousExamStatus;
                if (previous is null)
                {
                    var exemption = await db.CourseExemptions.AsNoTracking().Where(x => x.StudentId == studentId && x.TeachingTaskId == taskId && x.Status == ApprovalStatus.Approved).OrderByDescending(x => x.ReviewedAt).Select(x => x.ReviewedAt).FirstOrDefaultAsync(ct);
                    var deferred = await db.DeferredExams.AsNoTracking().Where(x => x.StudentId == studentId && x.TeachingTaskId == taskId && x.Status == ApprovalStatus.Approved).OrderByDescending(x => x.ReviewedAt).Select(x => x.ReviewedAt).FirstOrDefaultAsync(ct);
                    previous = exemption.HasValue && (!deferred.HasValue || exemption >= deferred) ? GradeExamStatus.Exempt : deferred.HasValue ? GradeExamStatus.Deferred : GradeExamStatus.Normal;
                }
                grade.ExamStatus = previous.Value;
                grade.Result = decision.PreviousGradeResult;
                grade.TotalScore = GradeCalculator.CalculateTotal(grade.RegularScore, grade.FinalScore, grade.ItemScores.ToList(), grade.GradeSheet.RegularWeight, grade.GradeSheet.FinalWeight, grade.GradeSheet.Items.ToList(), grade.ExamStatus);
                grade.IsPassed = GradeCalculator.CalculatePassed(grade.GradeSheet.EvaluationMethod, grade.TotalScore, grade.Result);
                grade.GradePoint = GradeCalculator.CalculateGradePoint(grade.GradeSheet.EvaluationMethod, grade.TotalScore, grade.Result);
            }
        }
        return null;
    }
}
