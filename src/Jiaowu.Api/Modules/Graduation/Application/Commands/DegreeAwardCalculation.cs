using System.Globalization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Graduation.Application.Queries;
using Jiaowu.Api.Modules.Graduation.Domain;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Graduation.Application.Commands.GraduationTransaction;
using static Jiaowu.Api.Modules.Graduation.Application.GraduationResult;

namespace Jiaowu.Api.Modules.Graduation.Application.Commands;

internal sealed class DegreeAwardCalculation(AppDbContext db)
{
    public async Task ProcessAsync(Guid batchId, CancellationToken token)
    {
        await db.DegreeAwardBatches.Where(x => x.Id == batchId &&
                x.Status == DegreeAwardBatchStatus.Draft && x.CalculationStatus == AuditCalculationStatus.Queued)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.CalculationStatus, AuditCalculationStatus.Running), token);
        await CalculateAsync(batchId, true, token);
    }

    public Task<GraduationResult> CalculateAsync(Guid id, bool background, CancellationToken token) =>
        WriteAsync(db, () => CalculateCoreAsync(id, background, token), token);

    private async Task<GraduationResult> CalculateCoreAsync(Guid id, bool background, CancellationToken token)
    {
        var batch = await db.DegreeAwardBatches
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return Missing();
        if (batch.Status != DegreeAwardBatchStatus.Draft)
            return Conflict("GraduationAudits.Batch.PublishedCannotRecalculate");

        if (background)
        {
            if (!Busy(batch.CalculationStatus)) return Missing();
            if (!await AcademicManagerAccess.IsActiveAsync(db, batch.CalculationRequestedByUserId, token))
                return Fail(batch, GraduationText.ManagerRequired);
        }
        else if (Busy(batch.CalculationStatus))
            return Conflict("GraduationAudits.Batch.CalculationInProgress");

        var students = await db.Students.AsNoTracking()
            .Where(x => x.EnrollmentYear == batch.EnrollmentYear &&
                        (x.Status == StudentStatus.Active || x.Status == StudentStatus.Suspended ||
                         x.Status == StudentStatus.Graduated))
            .OrderBy(x => x.StudentNumber)
            .Select(x => new
            {
                x.Id,
                x.Status
            })
            .ToListAsync(token);
        var auditCandidates = await db.GraduationAuditResults.AsNoTracking()
            .Where(x => x.GraduationAuditBatch!.GraduationYear == batch.GraduationYear &&
                        x.GraduationAuditBatch.EnrollmentYear == batch.EnrollmentYear)
            .OrderByDescending(x => x.GraduationAuditBatch!.CalculatedAt).ThenByDescending(x => x.Id)
            .Select(x => new { x.Id, x.StudentId, x.Conclusion, x.MissingCourseNames, x.MissingCourseNamesEn })
            .ToListAsync(token);
        var auditsByStudent = auditCandidates
            .GroupBy(x => x.StudentId)
            .Select(x => x.First())
            .ToDictionary(x => x.StudentId);
        var gradePoints = await db.GradeRecords.AsNoTracking()
            .Where(x => (x.PublishedAt != null ||
                         x.GradeSheet!.Status == GradeSheetStatus.Published) &&
                        x.GradePoint.HasValue)
            .Where(x => x.Student!.EnrollmentYear == batch.EnrollmentYear)
            .Select(x => new
            {
                x.StudentId,
                GradePoint = x.GradePoint!.Value,
                x.GradeSheet!.TeachingTask!.Course!.Credits
            }).ToListAsync(token);

        var gradePointsByStudent = gradePoints
            .GroupBy(x => x.StudentId)
            .ToDictionary(group => group.Key, group => group.ToList());
        var theses = batch.ThesisRequirement == DegreeThesisRequirement.None ? new Dictionary<Guid, DegreeThesisSnapshot>() :
            await DegreeThesisSnapshots.LoadAsync(db, batch.GraduationYear, batch.EnrollmentYear, token);

        await db.DegreeAwardResults
            .Where(x => x.DegreeAwardBatchId == id)
            .ExecuteDeleteAsync(token);

        foreach (var student in students)
        {
            token.ThrowIfCancellationRequested();
            var thesis = theses.GetValueOrDefault(student.Id);
            var thesisStatus = batch.ThesisRequirement == DegreeThesisRequirement.None ? DegreeThesisStatus.NotRequired : thesis?.Status ?? DegreeThesisStatus.Missing;
            var audit = auditsByStudent.GetValueOrDefault(student.Id);
            var grades = gradePointsByStudent.GetValueOrDefault(student.Id) ?? [];
            var credits = grades.Sum(x => x.Credits);
            var average = credits == 0
                ? 0
                : Math.Round(
                    grades.Sum(x => x.GradePoint * x.Credits) / credits,
                    2,
                    MidpointRounding.AwayFromZero);
            var conclusion = DegreeAwardRules.Evaluate(
                audit?.Conclusion == GraduationAuditConclusion.Eligible,
                average, batch.MinimumGradePoint, DegreeAwardRules.ThesisEligible(batch.ThesisRequirement, thesisStatus));
            string Reason(CultureInfo culture, string? missing)
            {
                if (audit is null) return SharedResourceText.GetForCulture(culture, "DegreeAwards.Reasons.GraduationMissing");
                if (audit.Conclusion != GraduationAuditConclusion.Eligible)
                    return GraduationText.Limit(SharedResourceText.GetForCulture(culture, "DegreeAwards.Reasons.GraduationIneligible",
                        string.IsNullOrWhiteSpace(missing) ? SharedResourceText.GetForCulture(culture, "DegreeAwards.Reasons.CheckGraduation") : missing), 500);
                return average < batch.MinimumGradePoint ? SharedResourceText.GetForCulture(culture,
                    "DegreeAwards.Reasons.GpaBelow", average, batch.MinimumGradePoint) : string.Empty;
            }
            db.DegreeAwardResults.Add(new DegreeAwardResult
            {
                DegreeAwardBatchId = batch.Id,
                StudentId = student.Id,
                GraduationAuditResultId = audit?.Id,
                AverageGradePoint = average,
                ThesisProjectId = thesis?.ProjectId, ThesisTitle = thesis?.Title, ThesisScore = thesis?.Score,
                ThesisPublishedAt = thesis?.PublishedAt, ThesisStatus = thesisStatus,
                CalculatedConclusion = conclusion,
                Conclusion = conclusion,
                GraduationConclusionSnapshot = audit?.Conclusion,
                ExceptionReason = Reason(CultureInfo.InvariantCulture, audit?.MissingCourseNames),
                ExceptionReasonEn = Reason(CultureInfo.GetCultureInfo("en-US"), audit?.MissingCourseNamesEn ?? audit?.MissingCourseNames)
            });
        }
        batch.CalculatedAt = DateTime.UtcNow;
        batch.CalculationStatus = AuditCalculationStatus.Succeeded;
        batch.CalculationError = null;
        return Found(new { ResultCount = students.Count });
    }

    private static GraduationResult Fail(DegreeAwardBatch batch, string key)
    {
        batch.CalculationStatus = AuditCalculationStatus.Failed;
        batch.CalculationError = key;
        return new(GraduationStatus.Failed);
    }
}
