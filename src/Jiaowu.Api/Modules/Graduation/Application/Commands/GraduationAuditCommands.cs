using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Graduation.Contracts;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Graduation.Application.Commands.GraduationTransaction;
using static Jiaowu.Api.Modules.Graduation.Application.GraduationResult;

namespace Jiaowu.Api.Modules.Graduation.Application.Commands;

internal sealed class GraduationAuditCommands(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    public Task<GraduationResult> CreateBatch(
        GraduationAuditBatchRequest request,
        CancellationToken token) =>
        WriteAsync(db, async () =>
        {
            if (request.EnrollmentYear > request.GraduationYear)
                return Invalid(SharedResourceText.Get("GraduationAudits.EnrollmentYear.AfterGraduation"));
            var batch = new GraduationAuditBatch
            {
                Name = request.Name.Trim(),
                GraduationYear = request.GraduationYear,
                EnrollmentYear = request.EnrollmentYear,
                Notes = request.Notes?.Trim()
            };
            await db.GraduationAuditBatches.AddAsync(batch, token);
            return new(GraduationStatus.Created, new { batch.Id });
        }, token);

    public Task<GraduationResult> QueueCalculation(Guid id, CancellationToken token) =>
        WriteAsync(db, async () =>
        {
            var batch = await db.GraduationAuditBatches.FirstOrDefaultAsync(x => x.Id == id, token);
            if (batch is null) return Missing();
            if (batch.Status != GraduationAuditBatchStatus.Draft) return Conflict("GraduationAudits.Batch.PublishedCannotRecalculate");
            if (batch.CalculationStatus is AuditCalculationStatus.Queued or AuditCalculationStatus.Running)
                return Conflict("GraduationAudits.Batch.CalculationInProgress");
            await new GraduationQueue(db).EnqueueAsync([batch], [], currentUserDataScope.Current.UserId, token);
            return new(GraduationStatus.Queued, new { batch.Id, batch.CalculationStatus });
        }, token);

    public Task<GraduationResult> ReviewResult(
        Guid id,
        GraduationAuditDecisionRequest request,
        CancellationToken token) =>
        WriteAsync(db, async () =>
        {
            var result = await db.GraduationAuditResults
                .Include(x => x.GraduationAuditBatch)
                .Include(x => x.Student)
                .ThenInclude(x => x!.AdministrativeClass)
                .ThenInclude(x => x!.Major)
                .FirstOrDefaultAsync(x => x.Id == id, token);
            if (result is null) return Missing();
            var collegeId = currentUserDataScope.Current.ReviewCollege();
            if (collegeId.HasValue &&
                result.Student!.AdministrativeClass!.Major!.CollegeId != collegeId)
                return new(GraduationStatus.Forbidden);

            if (result.GraduationAuditBatch!.Status != GraduationAuditBatchStatus.Draft)
                return Conflict("GraduationAudits.Result.PublishedCannotEdit");
            if (Busy(result.GraduationAuditBatch.CalculationStatus))
                return Conflict("GraduationAudits.Batch.CalculationInProgress");
            if (!Enum.IsDefined(request.Conclusion) || request.Comment?.Trim().Length is null or < 5 or > 500)
                return Invalid(SharedResourceText.Get("GraduationAudits.Result.InvalidDecision"));
            result.Conclusion = request.Conclusion;
            result.IsOverridden = request.Conclusion != result.CalculatedConclusion;
            result.ReviewComment = request.Comment.Trim();
            result.ReviewedAt = DateTime.UtcNow;
            return new(GraduationStatus.Saved);
        }, token);

    public Task<GraduationResult> Publish(Guid id, CancellationToken token) =>
        WriteAsync(db, async () =>
        {
            var batch = await db.GraduationAuditBatches
                .FirstOrDefaultAsync(x => x.Id == id, token);
            if (batch is null) return Missing();
            if (batch.Status != GraduationAuditBatchStatus.Draft)
                return Conflict("GraduationAudits.Batch.AlreadyPublished");
            if (Busy(batch.CalculationStatus))
                return Conflict("GraduationAudits.Batch.CalculationInProgress");
            if (batch.CalculationStatus == AuditCalculationStatus.Failed)
                return Conflict("GraduationAudits.Batch.RecalculateFailed");
            if (!await db.GraduationAuditResults.AnyAsync(x => x.GraduationAuditBatchId == id, token))
                return Conflict("GraduationAudits.Batch.CalculateBeforePublish");

            batch.Status = GraduationAuditBatchStatus.Published;
            batch.PublishedAt = DateTime.UtcNow;
            await db.Students.Where(student => student.Status == StudentStatus.Active &&
                db.GraduationAuditResults.Any(x => x.GraduationAuditBatchId == id &&
                    x.StudentId == student.Id && x.Conclusion == GraduationAuditConclusion.Eligible))
                .ExecuteUpdateAsync(set => set.SetProperty(x => x.Status, StudentStatus.Graduated)
                    .SetProperty(x => x.UpdatedAt, DateTime.UtcNow), token);
            return new(GraduationStatus.Saved);
        }, token);

    public Task<GraduationResult> Delete(Guid id, CancellationToken token) =>
        WriteAsync(db, async () =>
        {
            var batch = await db.GraduationAuditBatches.FirstOrDefaultAsync(x => x.Id == id, token);
            if (batch is null) return Missing();
            if (batch.Status != GraduationAuditBatchStatus.Draft)
                return Conflict("GraduationAudits.Batch.PublishedCannotDelete");
            if (Busy(batch.CalculationStatus))
                return Conflict("GraduationAudits.Batch.CalculationInProgress");
            if (await db.DegreeAwardResults.AnyAsync(x => x.GraduationAuditResult!.GraduationAuditBatchId == id, token))
                return Conflict("GraduationAudits.Job.Referenced");
            db.GraduationAuditBatches.Remove(batch);
            return new(GraduationStatus.Saved);
        }, token);
}
