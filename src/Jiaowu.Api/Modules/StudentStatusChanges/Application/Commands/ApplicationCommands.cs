using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.StudentStatusChanges.Contracts;
using Jiaowu.Api.Modules.StudentStatusChanges.Domain;
using static Jiaowu.Api.Modules.StudentStatusChanges.Application.StatusResult;

namespace Jiaowu.Api.Modules.StudentStatusChanges.Application.Commands;

internal sealed class ApplicationCommands(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private readonly StatusAccess access = new(db, currentUserDataScope);

    public async Task<StatusResult> Create(
        StudentStatusChangeRequest request,
        CancellationToken token)
    {
        var userId = currentUserDataScope.Current.UserId;
        return await db.ExecuteInRetriableTransactionAsync<StatusResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var student = await db.Students.FirstOrDefaultAsync(x => x.UserId == userId, token);
            if (student is null) return new Blocked(SharedResourceText.Get("StudentStatusChanges.StudentProfile.NotLinked"));
            var result = await CreateForStudentAsync(student, request, userId, token);
            if (result is Created) await transaction.CommitAsync(token);
            return result;
        }, token, IsolationLevel.Serializable);
    }

    public async Task<StatusResult> CreateForStudent(Guid studentId, StudentStatusChangeRequest request, CancellationToken token)
    {
        return await db.ExecuteInRetriableTransactionAsync<StatusResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var student = await access.ScopedStudents().FirstOrDefaultAsync(x => x.Id == studentId, token);
            if (student is null) return new Missing();
            var result = await CreateForStudentAsync(student, request, currentUserDataScope.Current.UserId, token);
            if (result is Created) await transaction.CommitAsync(token);
            return result;
        }, token, IsolationLevel.Serializable);
    }

    private async Task<StatusResult> CreateForStudentAsync(Student student, StudentStatusChangeRequest request, Guid actorId, CancellationToken token)
    {
        if (student.IsArchived)
            return new Blocked(SharedResourceText.Get("StudentStatusChanges.Student.Archived"));
        var target = StatusRules.TargetStatus(request.Type, student.Status);
        if (!target.HasValue) return new Blocked(SharedResourceText.Get("StudentStatusChanges.Application.InvalidForCurrentStatus"));
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (request.Type == StudentStatusChangeType.Enlistment &&
            (!request.ServiceStartDate.HasValue || request.ServiceStartDate > today))
            return new Invalid(SharedResourceText.Get("StudentStatusChanges.Enlistment.DateRequired"));
        if (request.Type == StudentStatusChangeType.Enlistment && request.ServiceStartDate < student.EnrollmentDate)
            return new Invalid(SharedResourceText.Get("StudentStatusChanges.Enlistment.DateBeforeEnrollment"));
        if (request.Type == StudentStatusChangeType.Resumption && student.Status == StudentStatus.Retained)
        {
            var lastEnlistment = await db.StudentStatusChanges.AsNoTracking()
                .Where(x => x.StudentId == student.Id && x.Type == StudentStatusChangeType.Enlistment && x.State == StudentStatusChangeState.Approved)
                .OrderByDescending(x => x.ApprovedAt).FirstOrDefaultAsync(token);
            if (lastEnlistment is not null && (!request.DischargeDate.HasValue || request.DischargeDate > today ||
                    request.DischargeDate < lastEnlistment.ServiceStartDate))
                return new Invalid(SharedResourceText.Get("StudentStatusChanges.Resumption.DischargeDateRequired"));
            if (lastEnlistment is not null)
            {
                var latestReport = await db.StudentMilitaryDischargeReports.AsNoTracking().Where(x =>
                        x.StudentId == student.Id && x.EnlistmentChangeId == lastEnlistment.Id)
                    .OrderByDescending(x => x.ReportedAt).ThenByDescending(x => x.Id)
                    .FirstOrDefaultAsync(token);
                if (latestReport is not null && latestReport.DischargeDate != request.DischargeDate)
                    return new Blocked(SharedResourceText.Get("StudentStatusChanges.Resumption.DischargeDateMismatch"));
            }
        }
        if (request.Type is StudentStatusChangeType.Suspension or StudentStatusChangeType.Withdrawal or StudentStatusChangeType.Enlistment or StudentStatusChangeType.Resumption or StudentStatusChangeType.Demotion or StudentStatusChangeType.ClassTransfer or StudentStatusChangeType.MajorTransfer)
        {
            var term = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(
                x => x.Id == request.AffectedTermId, token);
            if (term is null)
                return new Invalid(SharedResourceText.Get("StudentStatusChanges.Application.EffectiveTermRequired"));
            if (term.StartDate > DateOnly.FromDateTime(DateTime.UtcNow))
                return new Invalid(SharedResourceText.Get("StudentStatusChanges.Application.FutureTermNotAllowed"));
        }
        if (request.Type is StudentStatusChangeType.Resumption or StudentStatusChangeType.Demotion or StudentStatusChangeType.ClassTransfer or StudentStatusChangeType.MajorTransfer)
        {
            var originalClass = await db.AdministrativeClasses.AsNoTracking()
                .Include(x => x.Major)
                .SingleAsync(x => x.Id == student.AdministrativeClassId, token);
            var targetClass = await db.AdministrativeClasses.AsNoTracking()
                .Include(x => x.Major)
                .FirstOrDefaultAsync(x => x.Id == request.TargetClassId && x.IsEnabled, token);
            if (targetClass is null || !StatusRules.ValidTargetClass(request.Type, originalClass, targetClass))
                return new Invalid(SharedResourceText.Get("StudentStatusChanges.Application.TargetClassInvalid"));
            if (request.Type == StudentStatusChangeType.Demotion && targetClass.Grade <= originalClass.Grade)
                return new Invalid(SharedResourceText.Get("StudentStatusChanges.Application.DemotionTargetGrade"));
        }
        if (await db.StudentStatusChanges.AnyAsync(x => x.StudentId == student.Id &&
                x.State != StudentStatusChangeState.Approved &&
                x.State != StudentStatusChangeState.Rejected &&
                x.State != StudentStatusChangeState.Cancelled, token))
            return new Blocked(SharedResourceText.Get("StudentStatusChanges.Application.AlreadyPending"));
        var change = new StudentStatusChange
        {
            StudentId = student.Id,
            Type = request.Type,
            SubmittedByUserId = actorId,
            OriginalStatus = student.Status,
            TargetStatus = target.Value,
            Reason = request.Reason.Trim(),
            AffectedTermId = request.AffectedTermId,
            OriginalClassId = student.AdministrativeClassId,
            TargetClassId = request.Type is StudentStatusChangeType.Resumption or StudentStatusChangeType.Demotion or StudentStatusChangeType.ClassTransfer or StudentStatusChangeType.MajorTransfer ? request.TargetClassId : null,
            ServiceStartDate = request.Type == StudentStatusChangeType.Enlistment ? request.ServiceStartDate : null,
            DischargeDate = request.Type == StudentStatusChangeType.Resumption ? request.DischargeDate : null
        };
        db.StudentStatusChanges.Add(change);
        await db.SaveChangesAsync(token);
        return new Created(new { change.Id });
    }

    public async Task<StatusResult> Cancel(Guid id, CancellationToken token)
    {
        var userId = currentUserDataScope.Current.UserId;
        var change = await db.StudentStatusChanges.FirstOrDefaultAsync(
            x => x.Id == id && x.Student!.UserId == userId, token);
        if (change is null) return new Missing();
        if (change.State != StudentStatusChangeState.Submitted)
            return new Blocked(SharedResourceText.Get("StudentStatusChanges.Application.WithdrawBeforeReviewOnly"));

        var cancelledAt = DateTime.UtcNow;
        change.State = StudentStatusChangeState.Cancelled;
        change.ReviewedAt = cancelledAt;
        db.StudentStatusChangeEvents.Add(new StudentStatusChangeEvent
        {
            StudentStatusChangeId = change.Id,
            FromState = StudentStatusChangeState.Submitted,
            ToState = StudentStatusChangeState.Cancelled,
            ActorUserId = userId,
            OccurredAt = cancelledAt
        });
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { return new Blocked(SharedResourceText.Get("StudentStatusChanges.Application.StateChanged")); }
        return new Saved();
    }
}
