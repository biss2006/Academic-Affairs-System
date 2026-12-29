using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.StudentStatusChanges.Contracts;
using static Jiaowu.Api.Modules.StudentStatusChanges.Application.StatusResult;

namespace Jiaowu.Api.Modules.StudentStatusChanges.Application.Queries;

internal sealed class StatusQueries(AppDbContext db, ICurrentUserDataScope currentUserDataScope)
{
    private readonly StatusAccess access = new(db, currentUserDataScope);

    public async Task<StatusResult> Get(
        int page = 1,
        int pageSize = 20,
        CancellationToken token = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            return new Invalid(SharedResourceText.Get("StudentStatusChanges.Page.Range"));

        var source = access.ScopedChanges().AsNoTracking();
        var userScope = currentUserDataScope.Current;
        var total = await source.CountAsync(token);
        var actionableTotal = await source.CountAsync(change =>
            (change.State == StudentStatusChangeState.Submitted &&
             userScope.IsInRole(SystemRoles.Counselor)) ||
            (change.State == StudentStatusChangeState.CounselorApproved &&
             userScope.IsInRole(SystemRoles.CollegeAdmin)) ||
            (change.State == StudentStatusChangeState.CollegeApproved &&
             change.Type == StudentStatusChangeType.MajorTransfer &&
             change.ReceivingCollegeReviewedAt == null &&
             change.OriginalClass!.Major!.CollegeId != change.TargetClass!.Major!.CollegeId &&
             userScope.IsInRole(SystemRoles.CollegeAdmin) &&
             (userScope.Scope == DataScope.All || change.TargetClass.Major.CollegeId == userScope.RestrictedCollegeId)) ||
            (change.State == StudentStatusChangeState.CollegeApproved &&
             (userScope.IsInRole(SystemRoles.AcademicAdmin) ||
              userScope.IsInRole(SystemRoles.SuperAdmin))), token);
        var finishedTotal = await source.CountAsync(change =>
            change.State == StudentStatusChangeState.Approved ||
            change.State == StudentStatusChangeState.Rejected ||
            change.State == StudentStatusChangeState.Cancelled, token);
        var items = await source
            .OrderByDescending(x => x.SubmittedAt)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new StudentStatusChangeListItem(
                x.Id,
                x.StudentId,
                x.Student!.StudentNumber,
                x.Student.Name,
                x.Student.AdministrativeClass!.Name,
                x.Student.AdministrativeClass.Major!.College!.Name,
                x.Type,
                x.OriginalStatus,
                x.TargetStatus,
                x.Reason,
                x.State,
                x.ReviewComment,
                x.SubmittedAt,
                x.ReviewedAt,
                x.ApprovedAt,
                x.SubmittedByUserId,
                db.Users.Where(u => u.Id == x.SubmittedByUserId).Select(u => u.DisplayName).FirstOrDefault(),
                x.Student.UserId,
                x.AffectedTermId,
                x.AffectedTerm == null ? null : x.AffectedTerm.Name,
                x.OriginalClass == null ? null : x.OriginalClass.Name,
                x.TargetClass == null ? null : x.TargetClass.Name,
                x.ServiceStartDate, x.DischargeDate,
                x.OriginalClass == null ? x.Student.AdministrativeClass.Major!.CollegeId : x.OriginalClass.Major!.CollegeId,
                x.TargetClass == null ? null : (Guid?)x.TargetClass.Major!.CollegeId,
                x.ReceivingCollegeId, x.ReceivingCollegeReviewerId, x.ReceivingCollegeReviewedAt, x.ReceivingCollegeReviewComment))
            .ToListAsync(token);
        return new Data(new StudentStatusChangePage(
            items, total, page, pageSize, actionableTotal, finishedTotal));
    }

    public async Task<StatusResult> GetOptions(CancellationToken token)
    {
        var userId = currentUserDataScope.Current.UserId;
        var student = await db.Students.AsNoTracking()
            .Include(x => x.AdministrativeClass).ThenInclude(x => x!.Major)
            .FirstOrDefaultAsync(x => x.UserId == userId, token);
        if (student is null) return new Blocked(SharedResourceText.Get("StudentStatusChanges.StudentProfile.NotLinked"));

        return new Data(await BuildOptionsAsync(student, token));
    }

    public async Task<StatusResult> SearchStudents(string? keyword, CancellationToken token)
    {
        keyword = keyword?.Trim();
        if (string.IsNullOrEmpty(keyword) || keyword.Length < 2)
            return new Invalid(SharedResourceText.Get("StudentStatusChanges.Search.MinimumLength"));
        return new Data(await access.ScopedStudents().AsNoTracking().Where(x => !x.IsArchived &&
                (x.StudentNumber.Contains(keyword) || x.Name.Contains(keyword)))
            .OrderBy(x => x.StudentNumber).Take(20)
            .Select(x => new { x.Id, x.StudentNumber, x.Name, ClassName = x.AdministrativeClass!.Name })
            .ToListAsync(token));
    }

    public async Task<StatusResult> GetDischargeDeadlines(CancellationToken token)
    {
        var students = access.ScopedStudents().Where(x => !x.IsArchived && x.Status == StudentStatus.Retained);
        var reports = await db.StudentMilitaryDischargeReports.AsNoTracking()
            .Where(report => students.Any(student => student.Id == report.StudentId) &&
                db.StudentStatusChanges.Where(change => change.StudentId == report.StudentId &&
                    change.Type == StudentStatusChangeType.Enlistment && change.State == StudentStatusChangeState.Approved)
                    .OrderByDescending(change => change.ApprovedAt).ThenByDescending(change => change.Id)
                    .Select(change => change.Id).FirstOrDefault() == report.EnlistmentChangeId &&
                db.StudentMilitaryDischargeReports.Where(other => other.StudentId == report.StudentId &&
                    other.EnlistmentChangeId == report.EnlistmentChangeId)
                    .OrderByDescending(other => other.ReportedAt).ThenByDescending(other => other.Id)
                    .Select(other => other.Id).FirstOrDefault() == report.Id)
            .OrderBy(report => report.DischargeDate).ThenBy(report => report.StudentId)
            .Take(100)
            .Select(report => new
            {
                report.StudentId,
                report.DischargeDate,
                report.ReportedAt,
                StudentNumber = db.Students.Where(student => student.Id == report.StudentId).Select(student => student.StudentNumber).FirstOrDefault(),
                StudentName = db.Students.Where(student => student.Id == report.StudentId).Select(student => student.Name).FirstOrDefault(),
                ClassName = db.Students.Where(student => student.Id == report.StudentId).Select(student => student.AdministrativeClass!.Name).FirstOrDefault()
            }).ToListAsync(token);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return new Data(reports.Select(report => new
        {
            report.StudentId,
            report.StudentNumber,
            report.StudentName,
            report.ClassName,
            report.DischargeDate,
            report.ReportedAt,
            RetainedUntil = report.DischargeDate.AddYears(2),
            DaysRemaining = report.DischargeDate.AddYears(2).DayNumber - today.DayNumber
        }));
    }

    public async Task<StatusResult> GetStudentOptions(Guid studentId, CancellationToken token)
    {
        var student = await access.ScopedStudents().AsNoTracking().Include(x => x.AdministrativeClass).ThenInclude(x => x!.Major)
            .FirstOrDefaultAsync(x => x.Id == studentId && !x.IsArchived, token);
        return student is null ? new Missing() : new Data(await BuildOptionsAsync(student, token));
    }

    private async Task<object> BuildOptionsAsync(Student student, CancellationToken token)
    {
        var types = student.Status switch
        {
            StudentStatus.Active => new[]
            {
                StudentStatusChangeType.Suspension,
                StudentStatusChangeType.Enlistment,
                StudentStatusChangeType.Demotion,
                StudentStatusChangeType.ClassTransfer,
                StudentStatusChangeType.MajorTransfer,
                StudentStatusChangeType.Withdrawal
            },
            StudentStatus.Suspended or StudentStatus.Retained => new[]
            {
                StudentStatusChangeType.Resumption,
                StudentStatusChangeType.Withdrawal
            },
            _ => []
        };
        var hasPending = await db.StudentStatusChanges.AnyAsync(x =>
            x.StudentId == student.Id &&
            (x.State == StudentStatusChangeState.Submitted ||
             x.State == StudentStatusChangeState.CounselorApproved ||
             x.State == StudentStatusChangeState.CollegeApproved), token);
        var enlistment = student.Status == StudentStatus.Retained
            ? await db.StudentStatusChanges.AsNoTracking().Where(x => x.StudentId == student.Id &&
                x.Type == StudentStatusChangeType.Enlistment && x.State == StudentStatusChangeState.Approved)
                .OrderByDescending(x => x.ApprovedAt).Select(x => new { x.Id, x.ServiceStartDate }).FirstOrDefaultAsync(token)
            : null;
        var report = enlistment is null ? null : await db.StudentMilitaryDischargeReports.AsNoTracking()
            .Where(x => x.StudentId == student.Id && x.EnlistmentChangeId == enlistment.Id)
            .OrderByDescending(x => x.ReportedAt).ThenByDescending(x => x.Id)
            .Select(x => new { x.DischargeDate, x.ReportedAt }).FirstOrDefaultAsync(token);
        var retainedUntil = report?.DischargeDate.AddYears(2);
        return new
        {
            student.Status,
            Types = types,
            HasPending = hasPending,
            CurrentClassId = student.AdministrativeClassId,
            MajorId = student.AdministrativeClass!.MajorId,
            CurrentGrade = student.AdministrativeClass.Grade,
            CollegeId = student.AdministrativeClass.Major!.CollegeId,
            RequiresDischargeDate = enlistment is not null,
            DischargeDate = report?.DischargeDate,
            DischargeReportedAt = report?.ReportedAt,
            RetainedUntil = retainedUntil,
            RetentionDaysRemaining = retainedUntil?.DayNumber - DateOnly.FromDateTime(DateTime.UtcNow).DayNumber
        };
    }

    public async Task<StatusResult> GetMyDischargeReports(CancellationToken token)
    {
        var userId = currentUserDataScope.Current.UserId;
        var student = await db.Students.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId, token);
        return student is null ? new Blocked(SharedResourceText.Get("StudentStatusChanges.StudentProfile.NotLinked")) : new Data(await LoadDischargeReportsAsync(student.Id, token));
    }

    public async Task<StatusResult> GetStudentDischargeReports(Guid studentId, CancellationToken token)
    {
        if (!await access.ScopedStudents().AnyAsync(x => x.Id == studentId, token)) return new Missing();
        return new Data(await LoadDischargeReportsAsync(studentId, token));
    }

    private async Task<object> LoadDischargeReportsAsync(Guid studentId, CancellationToken token) =>
        await db.StudentMilitaryDischargeReports.AsNoTracking().Where(x => x.StudentId == studentId)
            .OrderByDescending(x => x.ReportedAt).ThenByDescending(x => x.Id)
            .Select(x => new
            {
                x.Id,
                x.DischargeDate,
                x.ReportedAt,
                x.ReportedByUserId,
                x.Notes,
                ReportedByName = db.Users.Where(u => u.Id == x.ReportedByUserId).Select(u => u.DisplayName).FirstOrDefault(),
                ServiceStartDate = x.EnlistmentChange!.ServiceStartDate
            })
            .ToListAsync(token);
}
