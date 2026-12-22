using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Graduation.Contracts;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Graduation.Application.Commands.GraduationTransaction;
using static Jiaowu.Api.Modules.Graduation.Application.GraduationResult;

namespace Jiaowu.Api.Modules.Graduation.Application.Commands;

internal sealed class DegreeAwardCommands(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    public Task<GraduationResult> Create(
        DegreeAwardBatchRequest request,
        CancellationToken token) =>
        WriteAsync(db, async () =>
        {
            if (request.EnrollmentYear > request.GraduationYear)
                return Invalid(SharedResourceText.Get("GraduationAudits.EnrollmentYear.AfterGraduation"));
            if (!Enum.IsDefined(request.ThesisRequirement)) return Invalid(SharedResourceText.Get("DegreeAwards.Thesis.InvalidRequirement"));
            var batch = new DegreeAwardBatch
            {
                Name = request.Name.Trim(),
                GraduationYear = request.GraduationYear,
                EnrollmentYear = request.EnrollmentYear,
                DegreeName = request.DegreeName.Trim(),
                MinimumGradePoint = request.MinimumGradePoint,
                ThesisRequirement = request.ThesisRequirement,
                Notes = request.Notes?.Trim()
            };
            await db.DegreeAwardBatches.AddAsync(batch, token);
            return new(GraduationStatus.Created, new { batch.Id });
        }, token);

    public Task<GraduationResult> QueueCalculation(Guid id, CancellationToken token) =>
        WriteAsync(db, async () =>
        {
            var batch = await db.DegreeAwardBatches.FirstOrDefaultAsync(x => x.Id == id, token);
            if (batch is null) return Missing();
            if (batch.Status != DegreeAwardBatchStatus.Draft) return Conflict("GraduationAudits.Batch.PublishedCannotRecalculate");
            if (batch.CalculationStatus is AuditCalculationStatus.Queued or AuditCalculationStatus.Running)
                return Conflict("GraduationAudits.Batch.CalculationInProgress");
            await new GraduationQueue(db).EnqueueAsync([], [batch], currentUserDataScope.Current.UserId, token);
            return new(GraduationStatus.Queued, new { batch.Id, batch.CalculationStatus });
        }, token);

    public Task<GraduationResult> Review(
        Guid id,
        DegreeAwardDecisionRequest request,
        CancellationToken token) =>
        WriteAsync(db, async () =>
        {
            var result = await db.DegreeAwardResults
                .Include(x => x.DegreeAwardBatch)
                .Include(x => x.Student)
                .ThenInclude(x => x!.AdministrativeClass)
                .ThenInclude(x => x!.Major)
                .FirstOrDefaultAsync(x => x.Id == id, token);
            if (result is null) return Missing();
            var collegeId = currentUserDataScope.Current.ReviewCollege();
            if (collegeId.HasValue &&
                result.Student!.AdministrativeClass!.Major!.CollegeId != collegeId)
                return new(GraduationStatus.Forbidden);

            if (result.DegreeAwardBatch!.Status != DegreeAwardBatchStatus.Draft)
                return Conflict("DegreeAwards.Messages.PublishedCannotEdit");
            if (Busy(result.DegreeAwardBatch.CalculationStatus))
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
            var batch = await db.DegreeAwardBatches
                .FirstOrDefaultAsync(x => x.Id == id, token);
            if (batch is null) return Missing();
            if (batch.Status != DegreeAwardBatchStatus.Draft)
                return Conflict("GraduationAudits.Batch.AlreadyPublished");
            if (batch.CalculationStatus is AuditCalculationStatus.Queued or AuditCalculationStatus.Running)
                return Conflict("GraduationAudits.Batch.CalculationInProgress");
            if (batch.CalculationStatus == AuditCalculationStatus.Failed)
                return Conflict("GraduationAudits.Batch.RecalculateFailed");
            if (!await db.DegreeAwardResults.AnyAsync(x => x.DegreeAwardBatchId == id, token))
                return Conflict("DegreeAwards.Messages.NoPublishableResults");
            var stale = await StaleSources(db, batch).AnyAsync(token);
            if (stale) return Conflict("DegreeAwards.Messages.AuditChanged");
            batch.Status = DegreeAwardBatchStatus.Published;
            batch.PublishedAt = DateTime.UtcNow;
            return new(GraduationStatus.Saved);
        }, token);

    public Task<GraduationResult> Delete(Guid id, CancellationToken token) =>
        WriteAsync(db, async () =>
        {
            var batch = await db.DegreeAwardBatches.FirstOrDefaultAsync(x => x.Id == id, token);
            if (batch is null) return Missing();
            if (batch.Status != DegreeAwardBatchStatus.Draft)
                return Conflict("GraduationAudits.Batch.PublishedCannotDelete");
            if (Busy(batch.CalculationStatus))
                return Conflict("GraduationAudits.Batch.CalculationInProgress");
            db.DegreeAwardBatches.Remove(batch);
            return new(GraduationStatus.Saved);
        }, token);

    internal static IQueryable<DegreeAwardResult> StaleSources(AppDbContext db, DegreeAwardBatch batch)
    {
        // A draft may use provisional results. Publication must match the latest published audit for every student.
        var published = db.GraduationAuditResults.Where(x =>
            x.GraduationAuditBatch!.GraduationYear == batch.GraduationYear &&
            x.GraduationAuditBatch.EnrollmentYear == batch.EnrollmentYear &&
            x.GraduationAuditBatch.Status == GraduationAuditBatchStatus.Published);
        return db.DegreeAwardResults.Where(x => x.DegreeAwardBatchId == batch.Id)
            .Where(x => x.GraduationAuditResultId == null || x.GraduationConclusionSnapshot == null ||
                x.GraduationAuditResult!.Conclusion != x.GraduationConclusionSnapshot ||
                x.GraduationAuditResultId != published.Where(y => y.StudentId == x.StudentId)
                    .OrderByDescending(y => y.GraduationAuditBatch!.CalculatedAt).ThenByDescending(y => y.Id)
                    .Select(y => (Guid?)y.Id).FirstOrDefault());
    }
}
