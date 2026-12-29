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

internal sealed class DischargeCommands(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private readonly StatusAccess access = new(db, currentUserDataScope);

    public async Task<StatusResult> ReportMyDischarge(StudentDischargeReportRequest request, CancellationToken token) =>
        await RecordDischargeAsync(null, request, token);

    public async Task<StatusResult> ReportStudentDischarge(Guid studentId, StudentDischargeReportRequest request, CancellationToken token) =>
        await RecordDischargeAsync(studentId, request, token);

    private async Task<StatusResult> RecordDischargeAsync(Guid? studentId, StudentDischargeReportRequest request, CancellationToken token)
    {
        var scope = currentUserDataScope.Current;
        if (studentId is null && !scope.IsInRole(SystemRoles.Student)) return new Denied();
        if (request.DischargeDate == default || request.DischargeDate > DateOnly.FromDateTime(DateTime.UtcNow) || request.Notes?.Length > 500)
            return new Invalid(SharedResourceText.Get("StudentStatusChanges.Discharge.InvalidDate"));
        return await db.ExecuteInRetriableTransactionAsync<StatusResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var student = studentId.HasValue
                ? await access.ScopedStudents().FirstOrDefaultAsync(x => x.Id == studentId.Value, token)
                : await db.Students.FirstOrDefaultAsync(x => x.UserId == scope.UserId, token);
            if (student is null) return new Missing();
            if (student.IsArchived || student.Status != StudentStatus.Retained)
                return new Blocked(SharedResourceText.Get("StudentStatusChanges.Discharge.RetainedStatusRequired"));
            var enlistment = await db.StudentStatusChanges.AsNoTracking().Where(x => x.StudentId == student.Id &&
                x.Type == StudentStatusChangeType.Enlistment && x.State == StudentStatusChangeState.Approved)
                .OrderByDescending(x => x.ApprovedAt).FirstOrDefaultAsync(token);
            if (enlistment?.ServiceStartDate is null)
                return new Blocked(SharedResourceText.Get("StudentStatusChanges.Discharge.EnlistmentDateMissing"));
            if (request.DischargeDate < enlistment.ServiceStartDate)
                return new Invalid(SharedResourceText.Get("StudentStatusChanges.Discharge.DateBeforeEnlistment"));
            var report = new StudentMilitaryDischargeReport
            {
                StudentId = student.Id,
                EnlistmentChangeId = enlistment.Id,
                DischargeDate = request.DischargeDate,
                ReportedByUserId = scope.UserId,
                ReportedAt = DateTime.UtcNow,
                Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim()
            };
            db.StudentMilitaryDischargeReports.Add(report);
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return new Created(new { report.Id, report.DischargeDate, RetainedUntil = report.DischargeDate.AddYears(2) });
        }, token, IsolationLevel.Serializable);
    }
}
