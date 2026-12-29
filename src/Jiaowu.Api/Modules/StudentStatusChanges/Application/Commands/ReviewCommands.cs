using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.StudentStatusChanges.Contracts;
using Jiaowu.Api.Modules.StudentStatusChanges.Domain;
using Jiaowu.Api.Modules.StudentStatusChanges.Application.Queries;
using static Jiaowu.Api.Modules.StudentStatusChanges.Application.StatusResult;

namespace Jiaowu.Api.Modules.StudentStatusChanges.Application.Commands;

internal sealed class ReviewCommands(AppDbContext db, ICurrentUserDataScope currentUserDataScope, IStatusReviewEffects effects)
{
    private readonly StatusAccess access = new(db, currentUserDataScope);

    public async Task<StatusResult> Review(
        Guid id,
        StudentStatusReviewRequest request,
        CancellationToken token)
    {
        return await db.ExecuteInRetriableTransactionAsync<StatusResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var result = await ReviewCore(id, request, token);
            if (result is Saved) await transaction.CommitAsync(token);
            return result;
        }, token, IsolationLevel.Serializable);
    }

    public async Task<StatusResult> ReviewReceivingCollege(Guid id, StudentStatusReviewRequest request, CancellationToken token)
    {
        return await db.ExecuteInRetriableTransactionAsync<StatusResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var change = await db.StudentStatusChanges.Include(x => x.OriginalClass).ThenInclude(x => x!.Major)
                .Include(x => x.TargetClass).ThenInclude(x => x!.Major)
                .FirstOrDefaultAsync(x => x.Id == id, token);
            if (change is null) return new Missing();
            var scope = currentUserDataScope.Current;
            if (!scope.IsInRole(SystemRoles.CollegeAdmin) || change.Type != StudentStatusChangeType.MajorTransfer ||
                change.OriginalClass?.Major is null || change.TargetClass?.Major is null ||
                change.OriginalClass.Major.CollegeId == change.TargetClass.Major.CollegeId ||
                (scope.Scope != DataScope.All && (scope.Scope != DataScope.College || scope.RestrictedCollegeId != change.TargetClass.Major.CollegeId)))
                return new Denied();
            if (change.State != StudentStatusChangeState.CollegeApproved || change.ReceivingCollegeReviewedAt != null)
                return new Blocked(SharedResourceText.Get("StudentStatusChanges.Review.NotAtReceivingCollege"));
            if (!request.Approved && string.IsNullOrWhiteSpace(request.Comment))
                return new Invalid(SharedResourceText.Get("StudentStatusChanges.Review.ReceivingCollegeCommentRequired"));
            effects.RecordReceivingCollege(scope.UserId,
                change, change.TargetClass.Major.CollegeId, request.Approved, request.Comment);
            try { await db.SaveChangesAsync(token); }
            catch (DbUpdateConcurrencyException) { return new Blocked(SharedResourceText.Get("StudentStatusChanges.Application.StateChanged")); }
            await transaction.CommitAsync(token);
            return new Saved();
        }, token, IsolationLevel.Serializable);
    }

    private async Task<StatusResult> ReviewCore(Guid id, StudentStatusReviewRequest request, CancellationToken token)
    {
        var change = await access.ScopedChanges().Include(x => x.Student)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (change is null) return new Missing();
        var scope = currentUserDataScope.Current;
        if (!CanReviewCurrentStage(scope, change.State))
            return new Blocked(SharedResourceText.Get("StudentStatusChanges.Review.ActionNotAllowed"));

        var reviewedAt = DateTime.UtcNow;
        var releasedOfferingIds = new HashSet<Guid>();

        if (!request.Approved)
        {
            if (string.IsNullOrWhiteSpace(request.Comment))
                return new InvalidReview(
                    SharedResourceText.Get("StudentStatusChanges.Messages.ReviewCommentIncomplete"),
                    SharedResourceText.Get("StudentStatusChanges.Messages.RejectionCommentRequired"));
        }
        else if (change.State == StudentStatusChangeState.CollegeApproved)
        {
            if (change.Student!.Status != change.OriginalStatus)
                return new Blocked(SharedResourceText.Get("StudentStatusChanges.Review.StudentStatusChanged"));
            if (change.OriginalClassId.HasValue && change.Student.AdministrativeClassId != change.OriginalClassId)
                return new Blocked(SharedResourceText.Get("StudentStatusChanges.Review.StudentClassChanged"));
            if (change.Type == StudentStatusChangeType.Resumption && change.OriginalStatus == StudentStatus.Retained)
            {
                var enlistmentId = await db.StudentStatusChanges.AsNoTracking()
                    .Where(x => x.StudentId == change.StudentId && x.Type == StudentStatusChangeType.Enlistment &&
                        x.State == StudentStatusChangeState.Approved)
                    .OrderByDescending(x => x.ApprovedAt).Select(x => (Guid?)x.Id).FirstOrDefaultAsync(token);
                if (enlistmentId.HasValue)
                {
                    var latestReport = await db.StudentMilitaryDischargeReports.AsNoTracking()
                        .Where(x => x.StudentId == change.StudentId && x.EnlistmentChangeId == enlistmentId)
                        .OrderByDescending(x => x.ReportedAt).ThenByDescending(x => x.Id).FirstOrDefaultAsync(token);
                    if (latestReport is not null && latestReport.DischargeDate != change.DischargeDate)
                        return new Blocked(SharedResourceText.Get("StudentStatusChanges.Review.DischargeRecordChanged"));
                }
            }
            if (change.Type == StudentStatusChangeType.Resumption && change.TargetClassId.HasValue)
            {
                var originalMajor = await db.AdministrativeClasses.Where(x => x.Id == change.Student.AdministrativeClassId)
                    .Select(x => x.MajorId).SingleAsync(token);
                var targetClass = await db.AdministrativeClasses.FirstOrDefaultAsync(x => x.Id == change.TargetClassId &&
                    x.IsEnabled && x.MajorId == originalMajor, token);
                if (targetClass is null) return new Blocked(SharedResourceText.Get("StudentStatusChanges.Resumption.TargetClassUnavailable"));
                if (!change.AffectedTermId.HasValue)
                    return new Blocked(SharedResourceText.Get("StudentStatusChanges.Resumption.EffectiveTermMissing"));
                var resumptionTerm = await db.AcademicTerms.AsNoTracking().SingleAsync(x => x.Id == change.AffectedTermId, token);
                if (resumptionTerm.StartDate > DateOnly.FromDateTime(DateTime.UtcNow))
                    return new Blocked(SharedResourceText.Get("StudentStatusChanges.Resumption.FutureTermNotAllowed"));
                var previousLeave = await db.StudentStatusChanges.AsNoTracking()
                    .Where(x => x.StudentId == change.StudentId && x.State == StudentStatusChangeState.Approved &&
                        (x.Type == StudentStatusChangeType.Suspension || x.Type == StudentStatusChangeType.Enlistment) && x.AffectedTermId != null)
                    .OrderByDescending(x => x.ApprovedAt).Select(x => new { x.AffectedTerm!.StartDate })
                    .FirstOrDefaultAsync(token);
                if (previousLeave is null && targetClass.Id != change.Student.AdministrativeClassId)
                    return new Blocked(SharedResourceText.Get("StudentStatusChanges.Resumption.HistoryMissing"));
                if (previousLeave != null)
                {
                    if (resumptionTerm.StartDate < previousLeave.StartDate)
                        return new Blocked(SharedResourceText.Get("StudentStatusChanges.Resumption.TermBeforeSuspension"));
                    var missedTaskIds = await db.TeachingTasks.AsNoTracking()
                        .Where(x => x.AcademicTerm!.StartDate >= previousLeave.StartDate &&
                            x.AcademicTerm.StartDate < resumptionTerm.StartDate &&
                            x.Classes.Any(c => c.AdministrativeClassId == targetClass.Id) &&
                            !db.GradeRecords.Any(g => g.StudentId == change.StudentId && g.GradeSheet!.TeachingTaskId == x.Id) &&
                            !db.StudentStatusChangeCourseEffects.Any(e => e.StudentId == change.StudentId && e.TeachingTaskId == x.Id))
                        .Select(x => x.Id).ToListAsync(token);
                    foreach (var taskId in missedTaskIds)
                        db.StudentStatusChangeCourseEffects.Add(new StudentStatusChangeCourseEffect
                        {
                            StudentStatusChangeId = change.Id,
                            StudentId = change.StudentId,
                            TeachingTaskId = taskId
                        });
                }
                change.Student.AdministrativeClassId = targetClass.Id;
            }
            if (change.Type is StudentStatusChangeType.Demotion or StudentStatusChangeType.ClassTransfer or StudentStatusChangeType.MajorTransfer)
            {
                var originalClass = await db.AdministrativeClasses.AsNoTracking().Include(x => x.Major).SingleAsync(x => x.Id == change.Student.AdministrativeClassId, token);
                var targetClass = await db.AdministrativeClasses.AsNoTracking().Include(x => x.Major).FirstOrDefaultAsync(x => x.Id == change.TargetClassId && x.IsEnabled, token);
                if (targetClass is null || !StatusRules.ValidTargetClass(change.Type, originalClass, targetClass))
                    return new Blocked(SharedResourceText.Get("StudentStatusChanges.Review.TargetClassUnavailable"));
                if (change.Type == StudentStatusChangeType.MajorTransfer && targetClass.Major!.CollegeId != originalClass.Major!.CollegeId &&
                    (change.ReceivingCollegeReviewedAt is null || change.ReceivingCollegeId != targetClass.Major.CollegeId))
                    return new Blocked(SharedResourceText.Get("StudentStatusChanges.Review.ReceivingCollegeApprovalRequired"));
            }
            if (change.Type is StudentStatusChangeType.Suspension or StudentStatusChangeType.Withdrawal or StudentStatusChangeType.Enlistment or StudentStatusChangeType.Demotion or StudentStatusChangeType.ClassTransfer or StudentStatusChangeType.MajorTransfer)
            {
                if (change.AffectedTermId is null)
                    return new Blocked(SharedResourceText.Get("StudentStatusChanges.Review.TermMissing"));
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                if (await db.AcademicTerms.AnyAsync(x => x.Id == change.AffectedTermId &&
                        x.StartDate > today, token))
                    return new Blocked(SharedResourceText.Get("StudentStatusChanges.Review.FutureTermNotAllowed"));
                var impact = await new CourseImpactQuery(db).GetCourseImpactAsync(change, token);
                if (impact.Any(x => x.Disposition == "ReviewRequired"))
                    return new Blocked(SharedResourceText.Get("StudentStatusChanges.Review.UnpublishedGrades"));
                if (impact.Any(x => x.Disposition == "ArchiveDraftGrade") && !request.AcknowledgeDraftGradeArchive)
                    return new Blocked(SharedResourceText.Get("StudentStatusChanges.Review.UnsubmittedGrades"));
                await new CourseEffects(db, effects).ApplyAsync(change, impact, releasedOfferingIds, scope.UserId, reviewedAt, token);
            }
            change.Student!.Status = change.TargetStatus;
        }

        effects.Record(scope.UserId, change, request.Approved, request.Comment, reviewedAt);
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { return new Blocked(SharedResourceText.Get("StudentStatusChanges.Application.StateChanged")); }
        if (releasedOfferingIds.Count > 0)
        {
            await effects.PromoteAsync(releasedOfferingIds, token);
            await db.SaveChangesAsync(token);
        }
        return new Saved();
    }

    private static bool CanReviewCurrentStage(
        CurrentUserScope scope,
        StudentStatusChangeState state) =>
        state switch
        {
            StudentStatusChangeState.Submitted =>
                scope.IsInRole(SystemRoles.Counselor),
            StudentStatusChangeState.CounselorApproved =>
                scope.IsInRole(SystemRoles.CollegeAdmin),
            StudentStatusChangeState.CollegeApproved =>
                scope.IsInRole(SystemRoles.AcademicAdmin) ||
                scope.IsInRole(SystemRoles.SuperAdmin),
            _ => false
        };
}
