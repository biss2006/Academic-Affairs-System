using System.Data;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.StudentStatusChanges.Contracts;
using static Jiaowu.Api.Modules.StudentStatusChanges.Application.StatusResult;

namespace Jiaowu.Api.Modules.StudentStatusChanges.Application.Commands;

internal sealed class CorrectionCommands(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    public async Task<StatusResult> CorrectUnlinkedStudent(Guid studentId, StudentStatusCorrectionRequest request, CancellationToken token)
    {
        var scope = currentUserDataScope.Current;
        if (scope.Scope != DataScope.All || !(scope.IsInRole(SystemRoles.AcademicAdmin) || scope.IsInRole(SystemRoles.SuperAdmin)))
            return new Denied();
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length < 10 || request.Reason.Trim().Length > 1000 ||
            !Enum.IsDefined(request.ExpectedStatus) || !Enum.IsDefined(request.TargetStatus))
            return new Invalid(SharedResourceText.Get("StudentStatusChanges.Correction.ReasonAndStatusRequired"));
        return await db.ExecuteInRetriableTransactionAsync<StatusResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var student = await db.Students.FirstOrDefaultAsync(x => x.Id == studentId, token);
            if (student is null) return new Missing();
            if (student.IsArchived) return new Blocked(SharedResourceText.Get("StudentStatusChanges.Correction.ArchivedStudent"));
            if (student.Status != request.ExpectedStatus || student.AdministrativeClassId != request.ExpectedClassId)
                return new Blocked(SharedResourceText.Get("StudentStatusChanges.Correction.RecordChanged"));
            if (student.Status == request.TargetStatus && student.AdministrativeClassId == request.TargetClassId)
                return new Invalid(SharedResourceText.Get("StudentStatusChanges.Correction.NoChanges"));
            if (!await db.AdministrativeClasses.AnyAsync(x => x.Id == request.TargetClassId && x.IsEnabled, token))
                return new Invalid(SharedResourceText.Get("StudentStatusChanges.Correction.TargetClassUnavailable"));
            if (await db.TeachingTaskClasses.AnyAsync(x => x.AdministrativeClassId == student.AdministrativeClassId || x.AdministrativeClassId == request.TargetClassId, token) ||
                await db.CourseEnrollments.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.GradeRecords.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.ExperimentGradeRecords.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.ExperimentBookings.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.ExperimentCourseGrades.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.AttendanceRecords.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.AttendanceCheckInAttempts.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.ExamSeats.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.OtherExamResults.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.MakeupExamEnrollments.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.CourseExemptions.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.DeferredExams.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.CourseSubstitutions.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.GraduationAuditResults.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.DegreeAwardResults.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.GraduationClearanceRecords.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.OfficialDocuments.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.StudentAcademicStatistics.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.StudentAcademicTermStatistics.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.StudentMilitaryDischargeReports.AnyAsync(x => x.StudentId == studentId, token) ||
                await db.StudentStatusChanges.AnyAsync(x => x.StudentId == studentId && x.Type != StudentStatusChangeType.DataCorrection, token))
                return new Blocked(SharedResourceText.Get("StudentStatusChanges.Correction.HasRelatedRecords"));
            var now = DateTime.UtcNow;
            var change = new StudentStatusChange
            {
                StudentId = studentId,
                Type = StudentStatusChangeType.DataCorrection,
                OriginalStatus = student.Status,
                TargetStatus = request.TargetStatus,
                OriginalClassId = student.AdministrativeClassId,
                TargetClassId = request.TargetClassId,
                Reason = request.Reason.Trim(),
                SubmittedByUserId = scope.UserId,
                State = StudentStatusChangeState.Approved,
                SubmittedAt = now,
                ReviewedAt = now,
                ApprovedAt = now
            };
            db.StudentStatusChanges.Add(change);
            db.StudentStatusChangeEvents.Add(new StudentStatusChangeEvent
            {
                StudentStatusChangeId = change.Id,
                FromState = StudentStatusChangeState.Submitted,
                ToState = StudentStatusChangeState.Approved,
                ActorUserId = scope.UserId,
                OccurredAt = now,
                Comment = change.Reason
            });
            student.Status = request.TargetStatus;
            student.AdministrativeClassId = request.TargetClassId;
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return new Saved();
        }, token, IsolationLevel.Serializable);
    }
}
