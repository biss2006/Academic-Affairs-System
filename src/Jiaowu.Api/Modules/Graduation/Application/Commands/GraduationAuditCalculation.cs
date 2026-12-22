using System.Globalization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Graduation;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Graduation.Domain;
using Microsoft.EntityFrameworkCore;
using static Jiaowu.Api.Modules.Graduation.Application.Commands.GraduationTransaction;
using static Jiaowu.Api.Modules.Graduation.Application.GraduationResult;

namespace Jiaowu.Api.Modules.Graduation.Application.Commands;

internal sealed class GraduationAuditCalculation(AppDbContext db)
{
    public async Task ProcessAsync(Guid batchId, CancellationToken token)
    {
        await db.GraduationAuditBatches.Where(x => x.Id == batchId &&
                x.Status == GraduationAuditBatchStatus.Draft && x.CalculationStatus == AuditCalculationStatus.Queued)
            .ExecuteUpdateAsync(setters => setters.SetProperty(x => x.CalculationStatus, AuditCalculationStatus.Running), token);
        await CalculateAsync(batchId, true, token);
    }

    public Task<GraduationResult> CalculateAsync(Guid id, bool background, CancellationToken token) =>
        WriteAsync(db, () => CalculateCoreAsync(id, background, token), token);

    private async Task<GraduationResult> CalculateCoreAsync(Guid id, bool background, CancellationToken token)
    {
        var batch = await db.GraduationAuditBatches
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (batch is null) return Missing();
        if (batch.Status != GraduationAuditBatchStatus.Draft)
            return Conflict("GraduationAudits.Batch.PublishedCannotRecalculate");

        if (background)
        {
            if (!Busy(batch.CalculationStatus)) return Missing();
            if (!await AcademicManagerAccess.IsActiveAsync(db, batch.CalculationRequestedByUserId, token))
                return Fail(batch, GraduationText.ManagerRequired);
        }
        else if (Busy(batch.CalculationStatus))
            return Conflict("GraduationAudits.Batch.CalculationInProgress");

        // Historical published awards may still reference an audit that was a draft.
        if (await db.DegreeAwardResults.AnyAsync(x => x.GraduationAuditResult!.GraduationAuditBatchId == id &&
                x.DegreeAwardBatch!.Status == DegreeAwardBatchStatus.Published, token))
            return background ? Fail(batch, GraduationText.Referenced) : Conflict(GraduationText.Referenced);

        var students = await db.Students.AsNoTracking()
            .Where(x => x.EnrollmentYear == batch.EnrollmentYear &&
                        (x.Status == StudentStatus.Active ||
                         x.Status == StudentStatus.Suspended))
            .OrderBy(x => x.StudentNumber)
            .Select(x => new { x.Id, x.Status, x.AdministrativeClass!.MajorId, x.AdministrativeClass.Grade })
            .ToListAsync(token);
        var planGrades = students.Select(x => x.Grade).Distinct().ToArray();
        var plans = await db.CurriculumPlans.AsNoTracking()
            .Include(x => x.Modules)
            .ThenInclude(x => x.Courses)
            .ThenInclude(x => x.Course)
            .Where(x => planGrades.Contains(x.EffectiveGrade) &&
                        x.Status == CurriculumPlanStatus.Published)
            .ToListAsync(token);
        var grades = await db.GradeRecords.AsNoTracking()
            .Where(x => x.PublishedAt != null ||
                        x.GradeSheet!.Status == GradeSheetStatus.Published)
            .Where(x => x.Student!.EnrollmentYear == batch.EnrollmentYear &&
                        (x.Student.Status == StudentStatus.Active ||
                         x.Student.Status == StudentStatus.Suspended))
            .Select(x => new GradeSnapshot(
                x.StudentId,
                x.GradeSheet!.TeachingTask!.CourseId,
                x.GradeSheet.TeachingTask.Course!.Credits,
                x.TotalScore,
                x.ExamStatus,
                x.IsPassed))
            .ToListAsync(token);
        var substitutions = await db.CourseSubstitutions.AsNoTracking()
            .Where(x => x.Status == ApprovalStatus.Approved && x.CourseEquivalencyRuleId.HasValue)
            .Where(x => x.Student!.EnrollmentYear == batch.EnrollmentYear)
            .Select(x => new { x.StudentId, x.OriginalCourseId, x.SubstituteCourseId, x.CourseEquivalencyRuleId })
            .ToListAsync(token);

        var plansByMajor = plans
            .GroupBy(x => (x.MajorId, x.EffectiveGrade))
            .ToDictionary(group => group.Key, group => group.First());
        var gradesByStudent = grades
            .GroupBy(x => x.StudentId)
            .ToDictionary(group => group.Key, group => group.ToList());
        var substitutionsByStudent = substitutions.GroupBy(x => x.StudentId)
            .ToDictionary(group => group.Key, group => group.ToList());

        // Keep draft award snapshots but invalidate the source link when replacing the audit.
        await db.DegreeAwardResults.Where(x => x.GraduationAuditResult!.GraduationAuditBatchId == id &&
                x.DegreeAwardBatch!.Status == DegreeAwardBatchStatus.Draft)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.GraduationAuditResultId, (Guid?)null), token);
        await db.GraduationAuditResults
            .Where(x => x.GraduationAuditBatchId == id)
            .ExecuteDeleteAsync(token);

        foreach (var student in students)
        {
            token.ThrowIfCancellationRequested();
            plansByMajor.TryGetValue(
                (student.MajorId, student.Grade),
                out var plan);
            var studentGrades = gradesByStudent.GetValueOrDefault(student.Id) ?? [];
            var passedCourseIds = studentGrades
                .Where(IsPassed)
                .Select(x => x.CourseId)
                .Distinct()
                .ToHashSet();
            foreach (var substitution in substitutionsByStudent.GetValueOrDefault(student.Id) ?? [])
            {
                if (passedCourseIds.Contains(substitution.SubstituteCourseId))
                    passedCourseIds.Add(substitution.OriginalCourseId);
            }
            var earnedCredits = studentGrades
                .Where(IsPassed)
                .GroupBy(x => x.CourseId)
                .Sum(x => x.Max(item => item.Credits));
            var completion = CurriculumCompletionRules.Evaluate(
                plan?.Modules ?? [],
                passedCourseIds,
                CultureInfo.InvariantCulture);
            var english = CultureInfo.GetCultureInfo("en-US");
            string MissingCourses(CultureInfo culture, CurriculumCompletionSummary summary) =>
                plan is null ? SharedResourceText.GetForCulture(culture, "Curriculum.Completion.NoMatchingPublishedPlan")
                    : GraduationText.Limit(string.Join(SharedResourceText.GetForCulture(culture,
                        "ApprovalForms.Formatting.ListSeparator"), summary.MissingRequirements), 2000);
            var failedCourseCount = studentGrades
                .GroupBy(x => x.CourseId)
                .Count(x => !x.Any(IsPassed));
            var conclusion = GraduationAuditRules.Evaluate(
                plan is not null,
                student.Status,
                plan?.TotalCredits ?? 0,
                earnedCredits,
                completion.RequirementCount,
                completion.PassedRequirementCount,
                failedCourseCount);
            db.GraduationAuditResults.Add(new GraduationAuditResult
            {
                GraduationAuditBatchId = batch.Id,
                StudentId = student.Id,
                CurriculumPlanId = plan?.Id,
                StudentStatusSnapshot = student.Status,
                RequiredCredits = plan?.TotalCredits ?? 0,
                EarnedCredits = earnedCredits,
                RequiredCourseCount = completion.RequirementCount,
                PassedRequiredCourseCount = completion.PassedRequirementCount,
                FailedCourseCount = failedCourseCount,
                MissingCourseNames = MissingCourses(CultureInfo.InvariantCulture, completion),
                MissingCourseNamesEn = MissingCourses(english, CurriculumCompletionRules.Evaluate(
                    plan?.Modules ?? [], passedCourseIds, english)),
                CalculatedConclusion = conclusion,
                Conclusion = conclusion
            });
        }
        batch.CalculatedAt = DateTime.UtcNow;
        batch.CalculationStatus = AuditCalculationStatus.Succeeded;
        batch.CalculationError = null;
        return Found(new { ResultCount = students.Count });
    }

    private static GraduationResult Fail(GraduationAuditBatch batch, string key)
    {
        batch.CalculationStatus = AuditCalculationStatus.Failed;
        batch.CalculationError = key;
        return new(GraduationStatus.Failed);
    }

    private static bool IsPassed(GradeSnapshot grade) =>
        grade.ExamStatus == GradeExamStatus.Exempt ||
        grade.Passed == true ||
        grade.Passed is null && grade.TotalScore is decimal score && score >= 60;

    private sealed record GradeSnapshot(
        Guid StudentId,
        Guid CourseId,
        decimal Credits,
        decimal? TotalScore,
        GradeExamStatus ExamStatus,
        bool? Passed);
}
