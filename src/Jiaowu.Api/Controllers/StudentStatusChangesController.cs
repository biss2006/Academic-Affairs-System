using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Text.Json;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/student-status-changes")]
public sealed class StudentStatusChangesController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private static readonly IReadOnlyDictionary<string, string> StudentStatusChangesErrorKeys = new Dictionary<string, string>
    {
        ["页码必须大于 0，且每页条数应在 1 至 100 之间。"] = "StudentStatusChanges.Page.Range",
        ["当前账号未关联学生档案。"] = "StudentStatusChanges.StudentProfile.NotLinked",
        ["请输入至少两个字符的学号或姓名。"] = "StudentStatusChanges.Search.MinimumLength",
        ["请填写不晚于今天的有效退役日期，备注不超过 500 字。"] = "StudentStatusChanges.Discharge.InvalidDate",
        ["仅保留学籍期间可以登记退役信息。"] = "StudentStatusChanges.Discharge.RetainedStatusRequired",
        ["缺少已批准的入伍日期，需先核实历史学籍记录。"] = "StudentStatusChanges.Discharge.EnlistmentDateMissing",
        ["退役日期不能早于入伍日期。"] = "StudentStatusChanges.Discharge.DateBeforeEnlistment",
        ["该申请缺少受影响学期，请重新提交申请。"] = "StudentStatusChanges.Application.TermMissing",
        ["请填写 10 至 500 字的取消原因。"] = "StudentStatusChanges.Application.CancelReasonLength",
        ["只有已生效且具有起始学期的异动可以处理预约。"] = "StudentStatusChanges.Booking.ChangeNotEffective",
        ["预约已取消、已过期或不属于本次异动范围。"] = "StudentStatusChanges.Booking.Unavailable",
        ["该预约已由本次异动处理过，不能重复取消。"] = "StudentStatusChanges.Booking.AlreadyProcessed",
        ["学生档案已归档，不能发起新的学籍异动。"] = "StudentStatusChanges.Student.Archived",
        ["当前学籍状态不能申请该类异动。"] = "StudentStatusChanges.Application.InvalidForCurrentStatus",
        ["入伍保留学籍须填写不晚于今天的入伍日期。"] = "StudentStatusChanges.Enlistment.DateRequired",
        ["在校生入伍日期不能早于入学日期；新生保留入学资格需另行办理。"] = "StudentStatusChanges.Enlistment.DateBeforeEnrollment",
        ["退役复学须填写不晚于今天且不早于入伍日期的退役日期。"] = "StudentStatusChanges.Resumption.DischargeDateRequired",
        ["复学申请的退役日期与最新登记不一致，请先更正退役登记。"] = "StudentStatusChanges.Resumption.DischargeDateMismatch",
        ["申请必须选择有效的生效学期。"] = "StudentStatusChanges.Application.EffectiveTermRequired",
        ["异动当前在批准后立即生效，不能选择尚未开始的学期。"] = "StudentStatusChanges.Application.FutureTermNotAllowed",
        ["目标班级不符合异动类型要求。"] = "StudentStatusChanges.Application.TargetClassInvalid",
        ["降级目标班级须属于本专业的较低年级。"] = "StudentStatusChanges.Application.DemotionTargetGrade",
        ["已有一项学籍异动正在审核中。"] = "StudentStatusChanges.Application.AlreadyPending",
        ["请填写至少 10 个字的纠错原因，并选择有效的学籍状态。"] = "StudentStatusChanges.Correction.ReasonAndStatusRequired",
        ["学生档案已归档，不能直接纠错。"] = "StudentStatusChanges.Correction.ArchivedStudent",
        ["学籍状态或班级已变化，请刷新后重新核对。"] = "StudentStatusChanges.Correction.RecordChanged",
        ["纠错前后的状态和班级没有变化。"] = "StudentStatusChanges.Correction.NoChanges",
        ["目标班级不存在或不可用。"] = "StudentStatusChanges.Correction.TargetClassUnavailable",
        ["该学生或相关班级已有教学、考试或学籍异动记录，不能直接纠错；请按学籍异动流程处理并核对历史数据。"] = "StudentStatusChanges.Correction.HasRelatedRecords",
        ["当前申请不在待转入学院审核阶段。"] = "StudentStatusChanges.Review.NotAtReceivingCollege",
        ["转入学院驳回时必须填写审核意见。"] = "StudentStatusChanges.Review.ReceivingCollegeCommentRequired",
        ["申请状态已发生变化，请刷新后重试。"] = "StudentStatusChanges.Application.StateChanged",
        ["当前角色或审核阶段不允许执行该操作。"] = "StudentStatusChanges.Review.ActionNotAllowed",
        ["学生学籍状态已发生变化，请重新核对申请。"] = "StudentStatusChanges.Review.StudentStatusChanged",
        ["学生班级已发生变化，请重新核对申请。"] = "StudentStatusChanges.Review.StudentClassChanged",
        ["退役日期登记已变化，请驳回申请并重新提交。"] = "StudentStatusChanges.Review.DischargeRecordChanged",
        ["复学目标班级已不可用或不属于原专业。"] = "StudentStatusChanges.Resumption.TargetClassUnavailable",
        ["复学申请缺少生效学期，请驳回后重新提交。"] = "StudentStatusChanges.Resumption.EffectiveTermMissing",
        ["复学批准后立即生效，不能选择尚未开始的学期。"] = "StudentStatusChanges.Resumption.FutureTermNotAllowed",
        ["缺少带起始学期的休学或入伍记录，无法安全调整复学班级，请先核实历史学籍。"] = "StudentStatusChanges.Resumption.HistoryMissing",
        ["复学生效学期不能早于休学或入伍起始学期。"] = "StudentStatusChanges.Resumption.TermBeforeSuspension",
        ["目标班级已不可用或不符合异动要求。"] = "StudentStatusChanges.Review.TargetClassUnavailable",
        ["跨学院转专业须先经当前转入学院审核同意。"] = "StudentStatusChanges.Review.ReceivingCollegeApprovalRequired",
        ["该申请缺少受影响学期，请驳回后重新提交。"] = "StudentStatusChanges.Review.TermMissing",
        ["异动批准后立即生效，不能选择尚未开始的学期。"] = "StudentStatusChanges.Review.FutureTermNotAllowed",
        ["存在未发布或异常考核成绩，请先处理成绩后再批准。请查看课程影响预览。"] = "StudentStatusChanges.Review.UnpublishedGrades",
        ["存在未提交的成绩，请先核对课程影响并确认归档原成绩。"] = "StudentStatusChanges.Review.UnsubmittedGrades",
        ["只有尚未进入审核的申请可以撤回。"] = "StudentStatusChanges.Application.WithdrawBeforeReviewOnly",
    };

    [HttpGet]
    public async Task<ActionResult<StudentStatusChangePage>> Get(
        int page = 1,
        int pageSize = 20,
        CancellationToken token = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Page.Range"));

        var source = ScopedChanges().AsNoTracking();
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
        return Ok(new StudentStatusChangePage(
            items, total, page, pageSize, actionableTotal, finishedTotal));
    }

    [HttpGet("options")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetOptions(CancellationToken token)
    {
        var userId = currentUserDataScope.Current.UserId;
        var student = await db.Students.AsNoTracking()
            .Include(x => x.AdministrativeClass).ThenInclude(x => x!.Major)
            .FirstOrDefaultAsync(x => x.UserId == userId, token);
        if (student is null) return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.StudentProfile.NotLinked"));

        return Ok(await BuildOptionsAsync(student, token));
    }

    [HttpGet("students/search")]
    [Authorize(Roles = SystemRoles.Counselor + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> SearchStudents(string? keyword, CancellationToken token)
    {
        keyword = keyword?.Trim();
        if (string.IsNullOrEmpty(keyword) || keyword.Length < 2)
            return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Search.MinimumLength"));
        return Ok(await ScopedStudents().AsNoTracking().Where(x => !x.IsArchived &&
                (x.StudentNumber.Contains(keyword) || x.Name.Contains(keyword)))
            .OrderBy(x => x.StudentNumber).Take(20)
            .Select(x => new { x.Id, x.StudentNumber, x.Name, ClassName = x.AdministrativeClass!.Name })
            .ToListAsync(token));
    }

    [HttpGet("discharge-deadlines")]
    [Authorize(Roles = SystemRoles.Counselor + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> GetDischargeDeadlines(CancellationToken token)
    {
        var students = ScopedStudents().Where(x => !x.IsArchived && x.Status == StudentStatus.Retained);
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
        return Ok(reports.Select(report => new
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

    [HttpGet("students/{studentId:guid}/options")]
    [Authorize(Roles = SystemRoles.Counselor + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> GetStudentOptions(Guid studentId, CancellationToken token)
    {
        var student = await ScopedStudents().AsNoTracking().Include(x => x.AdministrativeClass).ThenInclude(x => x!.Major)
            .FirstOrDefaultAsync(x => x.Id == studentId && !x.IsArchived, token);
        return student is null ? NotFound() : Ok(await BuildOptionsAsync(student, token));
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

    [HttpGet("discharge-reports")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyDischargeReports(CancellationToken token)
    {
        var userId = currentUserDataScope.Current.UserId;
        var student = await db.Students.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == userId, token);
        return student is null ? ConflictProblem(SharedResourceText.Get("StudentStatusChanges.StudentProfile.NotLinked")) : Ok(await LoadDischargeReportsAsync(student.Id, token));
    }

    [HttpGet("students/{studentId:guid}/discharge-reports")]
    [Authorize(Roles = SystemRoles.Counselor + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> GetStudentDischargeReports(Guid studentId, CancellationToken token)
    {
        if (!await ScopedStudents().AnyAsync(x => x.Id == studentId, token)) return NotFound();
        return Ok(await LoadDischargeReportsAsync(studentId, token));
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

    [HttpPost("discharge-reports")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> ReportMyDischarge(StudentDischargeReportRequest request, CancellationToken token) =>
        await RecordDischargeAsync(null, request, token);

    [HttpPost("students/{studentId:guid}/discharge-reports")]
    [Authorize(Roles = SystemRoles.Counselor + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> ReportStudentDischarge(Guid studentId, StudentDischargeReportRequest request, CancellationToken token) =>
        await RecordDischargeAsync(studentId, request, token);

    private async Task<ActionResult> RecordDischargeAsync(Guid? studentId, StudentDischargeReportRequest request, CancellationToken token)
    {
        var scope = currentUserDataScope.Current;
        if (studentId is null && !scope.IsInRole(SystemRoles.Student)) return Forbid();
        if (request.DischargeDate == default || request.DischargeDate > DateOnly.FromDateTime(DateTime.UtcNow) || request.Notes?.Length > 500)
            return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Discharge.InvalidDate"));
        return await db.ExecuteInRetriableTransactionAsync<ActionResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var student = studentId.HasValue
                ? await ScopedStudents().FirstOrDefaultAsync(x => x.Id == studentId.Value, token)
                : await db.Students.FirstOrDefaultAsync(x => x.UserId == scope.UserId, token);
            if (student is null) return NotFound();
            if (student.IsArchived || student.Status != StudentStatus.Retained)
                return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Discharge.RetainedStatusRequired"));
            var enlistment = await db.StudentStatusChanges.AsNoTracking().Where(x => x.StudentId == student.Id &&
                x.Type == StudentStatusChangeType.Enlistment && x.State == StudentStatusChangeState.Approved)
                .OrderByDescending(x => x.ApprovedAt).FirstOrDefaultAsync(token);
            if (enlistment?.ServiceStartDate is null)
                return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Discharge.EnlistmentDateMissing"));
            if (request.DischargeDate < enlistment.ServiceStartDate)
                return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Discharge.DateBeforeEnlistment"));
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
            return Created(string.Empty, new { report.Id, report.DischargeDate, RetainedUntil = report.DischargeDate.AddYears(2) });
        }, token, IsolationLevel.Serializable);
    }

    [HttpGet("{id:guid}/course-impact")]
    public async Task<ActionResult> GetCourseImpact(Guid id, CancellationToken token)
    {
        var change = await ScopedChanges().Include(x => x.Student)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (change is null) return NotFound();
        if (change.Type is not (StudentStatusChangeType.Suspension or StudentStatusChangeType.Withdrawal or StudentStatusChangeType.Enlistment or StudentStatusChangeType.Demotion or StudentStatusChangeType.ClassTransfer or StudentStatusChangeType.MajorTransfer))
            return Ok(new { Items = Array.Empty<CourseImpactItem>() });
        if (change.AffectedTermId is null)
            return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Application.TermMissing"));
        var items = await GetCourseImpactAsync(change, token);
        return Ok(new { Items = items });
    }

    [HttpGet("{id:guid}/archived-grades")]
    public async Task<ActionResult> GetArchivedGrades(Guid id, CancellationToken token)
    {
        if (!await ScopedChanges().AnyAsync(x => x.Id == id, token)) return NotFound();
        var archives = await db.StudentStatusChangeGradeArchives.AsNoTracking()
            .Where(x => x.StudentStatusChangeId == id)
            .OrderBy(x => x.ArchivedAt)
            .Select(x => new
            {
                x.Id,
                x.TeachingTaskId,
                x.GradeSheetId,
                x.OriginalGradeRecordId,
                TaskName = db.TeachingTasks.Where(task => task.Id == x.TeachingTaskId).Select(task => task.Name).FirstOrDefault(),
                x.ArchivedByUserId,
                x.ArchivedAt,
                x.SnapshotJson
            })
            .ToListAsync(token);
        return Ok(archives.Select(x => new
        {
            x.Id,
            x.TeachingTaskId,
            x.TaskName,
            x.GradeSheetId,
            x.OriginalGradeRecordId,
            x.ArchivedByUserId,
            x.ArchivedAt,
            Snapshot = JsonSerializer.Deserialize<JsonElement>(x.SnapshotJson)
        }));
    }

    [HttpGet("{id:guid}/experiment-effects")]
    public async Task<ActionResult> GetExperimentEffects(Guid id, CancellationToken token)
    {
        if (!await ScopedChanges().AnyAsync(x => x.Id == id, token)) return NotFound();
        return Ok(await db.StudentStatusChangeExperimentEffects.AsNoTracking()
            .Where(x => x.StudentStatusChangeId == id)
            .OrderBy(x => x.CancelledAt)
            .Select(x => new
            {
                x.Id,
                x.ExperimentBookingId,
                x.ExperimentSessionId,
                x.CancelledAt,
                x.CancelledByUserId,
                x.Reason,
                SessionDate = db.ExperimentSessions.Where(session => session.Id == x.ExperimentSessionId)
                    .Select(session => (DateOnly?)session.SessionDate).FirstOrDefault(),
                ProjectName = db.ExperimentSessions.Where(session => session.Id == x.ExperimentSessionId)
                    .Select(session => session.ExperimentProject!.Name).FirstOrDefault(),
                TaskName = db.ExperimentSessions.Where(session => session.Id == x.ExperimentSessionId)
                    .Select(session => session.ExperimentProject!.TeachingTask!.Name).FirstOrDefault()
            })
            .ToListAsync(token));
    }

    [HttpGet("{id:guid}/experiment-follow-up")]
    public async Task<ActionResult> GetExperimentFollowUp(Guid id, CancellationToken token)
    {
        var change = await ScopedChanges().AsNoTracking().Include(x => x.AffectedTerm)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (change is null) return NotFound();
        if (change.State != StudentStatusChangeState.Approved || change.AffectedTerm is null) return Ok(Array.Empty<object>());
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
        return Ok(await FollowUpBookings(change, today).AsNoTracking().Select(x => new
        {
            BookingId = x.Id,
            x.ExperimentSessionId,
            SessionDate = x.ExperimentSession!.SessionDate,
            x.ExperimentSession.StartPeriod,
            x.ExperimentSession.PeriodCount,
            ProjectName = x.ExperimentProject!.Name,
            TaskName = x.ExperimentProject.TeachingTask!.Name
        }).ToListAsync(token));
    }

    [HttpPost("{id:guid}/experiment-follow-up/{bookingId:guid}/cancel")]
    [Authorize(Roles = SystemRoles.CollegeAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> CancelFollowUpExperiment(Guid id, Guid bookingId, StudentExperimentCancellationRequest request, CancellationToken token)
    {
        var scope = currentUserDataScope.Current;
        if (!(scope.IsInRole(SystemRoles.CollegeAdmin) || scope.IsInRole(SystemRoles.AcademicAdmin) || scope.IsInRole(SystemRoles.SuperAdmin))) return Forbid();
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length is < 10 or > 500)
            return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Application.CancelReasonLength"));
        return await db.ExecuteInRetriableTransactionAsync<ActionResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var change = await ScopedChanges().Include(x => x.AffectedTerm).FirstOrDefaultAsync(x => x.Id == id, token);
            if (change is null) return NotFound();
            if (change.State != StudentStatusChangeState.Approved || change.AffectedTerm is null)
                return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Booking.ChangeNotEffective"));
            var now = DateTime.UtcNow;
            var today = DateOnly.FromDateTime(now.AddHours(8));
            var booking = await FollowUpBookings(change, today).Include(x => x.ExperimentSession)
                .Include(x => x.ExperimentProject).ThenInclude(x => x!.TeachingTask).ThenInclude(x => x!.Course)
                .FirstOrDefaultAsync(x => x.Id == bookingId, token);
            if (booking is null) return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Booking.Unavailable"));
            if (!scope.CanAccessCollege(booking.ExperimentProject!.TeachingTask!.Course!.CollegeId)) return Forbid();
            if (await db.StudentStatusChangeExperimentEffects.AnyAsync(x => x.StudentStatusChangeId == id && x.ExperimentBookingId == bookingId, token))
                return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Booking.AlreadyProcessed"));
            booking.Status = ExperimentBookingStatus.Cancelled;
            booking.CancelledAt = now;
            booking.ExperimentSession!.ReservedCount = await db.ExperimentBookings.CountAsync(x =>
                x.ExperimentSessionId == booking.ExperimentSessionId && x.Status == ExperimentBookingStatus.Booked && x.Id != booking.Id, token);
            db.StudentStatusChangeExperimentEffects.Add(new StudentStatusChangeExperimentEffect
            {
                StudentStatusChangeId = id,
                ExperimentBookingId = booking.Id,
                ExperimentSessionId = booking.ExperimentSessionId,
                StudentId = booking.StudentId,
                CancelledAt = now,
                CancelledByUserId = scope.UserId,
                Reason = request.Reason.Trim()
            });
            await db.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
            return NoContent();
        }, token, IsolationLevel.Serializable);
    }

    private IQueryable<ExperimentBooking> FollowUpBookings(StudentStatusChange change, DateOnly today)
    {
        var source = db.ExperimentBookings.Where(x => x.StudentId == change.StudentId && x.Status == ExperimentBookingStatus.Booked &&
            x.ExperimentSession!.Status == ExperimentSessionStatus.Scheduled && x.ExperimentSession.SessionDate >= today);
        if (change.Type is StudentStatusChangeType.Suspension or StudentStatusChangeType.Enlistment or StudentStatusChangeType.Withdrawal)
        {
            var termStart = change.AffectedTerm!.StartDate;
            return source.Where(x => x.ExperimentProject!.TeachingTask!.AcademicTerm!.StartDate >= termStart);
        }
        return source.Where(x => db.StudentStatusChangeCourseEffects.Any(effect => effect.StudentStatusChangeId == change.Id &&
            effect.TeachingTaskId == x.ExperimentProject!.TeachingTaskId));
    }

    [HttpPost]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("StudentStatusChange")]
    public async Task<ActionResult> Create(
        StudentStatusChangeRequest request,
        CancellationToken token)
    {
        var userId = currentUserDataScope.Current.UserId;
        return await db.ExecuteInRetriableTransactionAsync<ActionResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var student = await db.Students.FirstOrDefaultAsync(x => x.UserId == userId, token);
            if (student is null) return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.StudentProfile.NotLinked"));
            var result = await CreateForStudentAsync(student, request, userId, token);
            if (result is CreatedResult) await transaction.CommitAsync(token);
            return result;
        }, token, IsolationLevel.Serializable);
    }

    [HttpPost("students/{studentId:guid}")]
    [Authorize(Roles = SystemRoles.Counselor + "," + SystemRoles.CollegeAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.SuperAdmin)]
    [ApprovalWindow("StudentStatusChange")]
    public async Task<ActionResult> CreateForStudent(Guid studentId, StudentStatusChangeRequest request, CancellationToken token)
    {
        return await db.ExecuteInRetriableTransactionAsync<ActionResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var student = await ScopedStudents().FirstOrDefaultAsync(x => x.Id == studentId, token);
            if (student is null) return NotFound();
            var result = await CreateForStudentAsync(student, request, currentUserDataScope.Current.UserId, token);
            if (result is CreatedResult) await transaction.CommitAsync(token);
            return result;
        }, token, IsolationLevel.Serializable);
    }

    private async Task<ActionResult> CreateForStudentAsync(Student student, StudentStatusChangeRequest request, Guid actorId, CancellationToken token)
    {
        if (student.IsArchived)
            return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Student.Archived"));
        var target = request.Type switch
        {
            StudentStatusChangeType.Suspension when student.Status == StudentStatus.Active =>
                StudentStatus.Suspended,
            StudentStatusChangeType.Enlistment when student.Status == StudentStatus.Active =>
                StudentStatus.Retained,
            StudentStatusChangeType.Demotion when student.Status == StudentStatus.Active =>
                StudentStatus.Active,
            StudentStatusChangeType.ClassTransfer or StudentStatusChangeType.MajorTransfer when student.Status == StudentStatus.Active =>
                StudentStatus.Active,
            StudentStatusChangeType.Resumption when student.Status is StudentStatus.Suspended or StudentStatus.Retained =>
                StudentStatus.Active,
            StudentStatusChangeType.Withdrawal when student.Status is StudentStatus.Active or StudentStatus.Suspended or StudentStatus.Retained =>
                StudentStatus.Withdrawn,
            _ => (StudentStatus?)null
        };
        if (!target.HasValue) return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Application.InvalidForCurrentStatus"));
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        if (request.Type == StudentStatusChangeType.Enlistment &&
            (!request.ServiceStartDate.HasValue || request.ServiceStartDate > today))
            return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Enlistment.DateRequired"));
        if (request.Type == StudentStatusChangeType.Enlistment && request.ServiceStartDate < student.EnrollmentDate)
            return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Enlistment.DateBeforeEnrollment"));
        if (request.Type == StudentStatusChangeType.Resumption && student.Status == StudentStatus.Retained)
        {
            var lastEnlistment = await db.StudentStatusChanges.AsNoTracking()
                .Where(x => x.StudentId == student.Id && x.Type == StudentStatusChangeType.Enlistment && x.State == StudentStatusChangeState.Approved)
                .OrderByDescending(x => x.ApprovedAt).FirstOrDefaultAsync(token);
            if (lastEnlistment is not null && (!request.DischargeDate.HasValue || request.DischargeDate > today ||
                    request.DischargeDate < lastEnlistment.ServiceStartDate))
                return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Resumption.DischargeDateRequired"));
            if (lastEnlistment is not null)
            {
                var latestReport = await db.StudentMilitaryDischargeReports.AsNoTracking().Where(x =>
                        x.StudentId == student.Id && x.EnlistmentChangeId == lastEnlistment.Id)
                    .OrderByDescending(x => x.ReportedAt).ThenByDescending(x => x.Id)
                    .FirstOrDefaultAsync(token);
                if (latestReport is not null && latestReport.DischargeDate != request.DischargeDate)
                    return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Resumption.DischargeDateMismatch"));
            }
        }
        if (request.Type is StudentStatusChangeType.Suspension or StudentStatusChangeType.Withdrawal or StudentStatusChangeType.Enlistment or StudentStatusChangeType.Resumption or StudentStatusChangeType.Demotion or StudentStatusChangeType.ClassTransfer or StudentStatusChangeType.MajorTransfer)
        {
            var term = await db.AcademicTerms.AsNoTracking().FirstOrDefaultAsync(
                x => x.Id == request.AffectedTermId, token);
            if (term is null)
                return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Application.EffectiveTermRequired"));
            if (term.StartDate > DateOnly.FromDateTime(DateTime.UtcNow))
                return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Application.FutureTermNotAllowed"));
        }
        if (request.Type is StudentStatusChangeType.Resumption or StudentStatusChangeType.Demotion or StudentStatusChangeType.ClassTransfer or StudentStatusChangeType.MajorTransfer)
        {
            var originalClass = await db.AdministrativeClasses.AsNoTracking()
                .Include(x => x.Major)
                .SingleAsync(x => x.Id == student.AdministrativeClassId, token);
            var targetClass = await db.AdministrativeClasses.AsNoTracking()
                .Include(x => x.Major)
                .FirstOrDefaultAsync(x => x.Id == request.TargetClassId && x.IsEnabled, token);
            if (targetClass is null || !ValidTargetClass(request.Type, originalClass, targetClass))
                return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Application.TargetClassInvalid"));
            if (request.Type == StudentStatusChangeType.Demotion && targetClass.Grade <= originalClass.Grade)
                return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Application.DemotionTargetGrade"));
        }
        if (await db.StudentStatusChanges.AnyAsync(x => x.StudentId == student.Id &&
                x.State != StudentStatusChangeState.Approved &&
                x.State != StudentStatusChangeState.Rejected &&
                x.State != StudentStatusChangeState.Cancelled, token))
            return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Application.AlreadyPending"));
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
        return Created(string.Empty, new { change.Id });
    }

    [HttpPost("students/{studentId:guid}/data-correction")]
    [Authorize(Roles = SystemRoles.AcademicAdmin + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> CorrectUnlinkedStudent(Guid studentId, StudentStatusCorrectionRequest request, CancellationToken token)
    {
        var scope = currentUserDataScope.Current;
        if (scope.Scope != DataScope.All || !(scope.IsInRole(SystemRoles.AcademicAdmin) || scope.IsInRole(SystemRoles.SuperAdmin)))
            return Forbid();
        if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length < 10 || request.Reason.Trim().Length > 1000 ||
            !Enum.IsDefined(request.ExpectedStatus) || !Enum.IsDefined(request.TargetStatus))
            return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Correction.ReasonAndStatusRequired"));
        return await db.ExecuteInRetriableTransactionAsync<ActionResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var student = await db.Students.FirstOrDefaultAsync(x => x.Id == studentId, token);
            if (student is null) return NotFound();
            if (student.IsArchived) return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Correction.ArchivedStudent"));
            if (student.Status != request.ExpectedStatus || student.AdministrativeClassId != request.ExpectedClassId)
                return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Correction.RecordChanged"));
            if (student.Status == request.TargetStatus && student.AdministrativeClassId == request.TargetClassId)
                return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Correction.NoChanges"));
            if (!await db.AdministrativeClasses.AnyAsync(x => x.Id == request.TargetClassId && x.IsEnabled, token))
                return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Correction.TargetClassUnavailable"));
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
                return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Correction.HasRelatedRecords"));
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
            return NoContent();
        }, token, IsolationLevel.Serializable);
    }

    [HttpPost("{id:guid}/review")]
    public async Task<ActionResult> Review(
        Guid id,
        StudentStatusReviewRequest request,
        CancellationToken token)
    {
        return await db.ExecuteInRetriableTransactionAsync<ActionResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var result = await ReviewCore(id, request, token);
            if (result is NoContentResult) await transaction.CommitAsync(token);
            return result;
        }, token, IsolationLevel.Serializable);
    }

    [HttpPost("{id:guid}/receiving-college-review")]
    [Authorize(Roles = SystemRoles.CollegeAdmin)]
    public async Task<ActionResult> ReviewReceivingCollege(Guid id, StudentStatusReviewRequest request, CancellationToken token)
    {
        return await db.ExecuteInRetriableTransactionAsync<ActionResult>(async transaction =>
        {
            db.ChangeTracker.Clear();
            var change = await db.StudentStatusChanges.Include(x => x.OriginalClass).ThenInclude(x => x!.Major)
                .Include(x => x.TargetClass).ThenInclude(x => x!.Major)
                .FirstOrDefaultAsync(x => x.Id == id, token);
            if (change is null) return NotFound();
            var scope = currentUserDataScope.Current;
            if (!scope.IsInRole(SystemRoles.CollegeAdmin) || change.Type != StudentStatusChangeType.MajorTransfer ||
                change.OriginalClass?.Major is null || change.TargetClass?.Major is null ||
                change.OriginalClass.Major.CollegeId == change.TargetClass.Major.CollegeId ||
                (scope.Scope != DataScope.All && (scope.Scope != DataScope.College || scope.RestrictedCollegeId != change.TargetClass.Major.CollegeId)))
                return Forbid();
            if (change.State != StudentStatusChangeState.CollegeApproved || change.ReceivingCollegeReviewedAt != null)
                return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Review.NotAtReceivingCollege"));
            if (!request.Approved && string.IsNullOrWhiteSpace(request.Comment))
                return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Review.ReceivingCollegeCommentRequired"));
            var now = DateTime.UtcNow;
            change.ReceivingCollegeId = change.TargetClass.Major.CollegeId;
            change.ReceivingCollegeReviewerId = scope.UserId;
            change.ReceivingCollegeReviewedAt = now;
            change.ReceivingCollegeReviewComment = request.Comment?.Trim();
            if (!request.Approved)
            {
                change.State = StudentStatusChangeState.Rejected;
                change.ReviewedAt = now;
                change.ReviewComment = change.ReceivingCollegeReviewComment;
                db.StudentStatusChangeEvents.Add(new StudentStatusChangeEvent
                {
                    StudentStatusChangeId = change.Id,
                    FromState = StudentStatusChangeState.CollegeApproved,
                    ToState = StudentStatusChangeState.Rejected,
                    ActorUserId = scope.UserId,
                    OccurredAt = now,
                    Comment = change.ReceivingCollegeReviewComment
                });
            }
            try { await db.SaveChangesAsync(token); }
            catch (DbUpdateConcurrencyException) { return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Application.StateChanged")); }
            await transaction.CommitAsync(token);
            return NoContent();
        }, token, IsolationLevel.Serializable);
    }

    private async Task<ActionResult> ReviewCore(Guid id, StudentStatusReviewRequest request, CancellationToken token)
    {
        var change = await ScopedChanges().Include(x => x.Student)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (change is null) return NotFound();
        var scope = currentUserDataScope.Current;
        if (!CanReviewCurrentStage(scope, change.State))
            return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Review.ActionNotAllowed"));

        var fromState = change.State;
        var reviewedAt = DateTime.UtcNow;
        var releasedOfferingIds = new HashSet<Guid>();

        if (!request.Approved)
        {
            if (string.IsNullOrWhiteSpace(request.Comment))
                return BadRequest(new ProblemDetails
                {
                    Title = SharedResourceText.Get("StudentStatusChanges.Messages.ReviewCommentIncomplete"),
                    Detail = SharedResourceText.Get("StudentStatusChanges.Messages.RejectionCommentRequired"),
                    Status = StatusCodes.Status400BadRequest
                });
            change.State = StudentStatusChangeState.Rejected;
        }
        else if (scope.IsInRole(SystemRoles.Counselor) &&
                 change.State == StudentStatusChangeState.Submitted)
            change.State = StudentStatusChangeState.CounselorApproved;
        else if (scope.IsInRole(SystemRoles.CollegeAdmin) &&
                 change.State == StudentStatusChangeState.CounselorApproved)
            change.State = StudentStatusChangeState.CollegeApproved;
        else if ((scope.IsInRole(SystemRoles.AcademicAdmin) ||
                  scope.IsInRole(SystemRoles.SuperAdmin)) &&
                 change.State == StudentStatusChangeState.CollegeApproved)
        {
            if (change.Student!.Status != change.OriginalStatus)
                return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Review.StudentStatusChanged"));
            if (change.OriginalClassId.HasValue && change.Student.AdministrativeClassId != change.OriginalClassId)
                return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Review.StudentClassChanged"));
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
                        return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Review.DischargeRecordChanged"));
                }
            }
            if (change.Type == StudentStatusChangeType.Resumption && change.TargetClassId.HasValue)
            {
                var originalMajor = await db.AdministrativeClasses.Where(x => x.Id == change.Student.AdministrativeClassId)
                    .Select(x => x.MajorId).SingleAsync(token);
                var targetClass = await db.AdministrativeClasses.FirstOrDefaultAsync(x => x.Id == change.TargetClassId &&
                    x.IsEnabled && x.MajorId == originalMajor, token);
                if (targetClass is null) return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Resumption.TargetClassUnavailable"));
                if (!change.AffectedTermId.HasValue)
                    return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Resumption.EffectiveTermMissing"));
                var resumptionTerm = await db.AcademicTerms.AsNoTracking().SingleAsync(x => x.Id == change.AffectedTermId, token);
                if (resumptionTerm.StartDate > DateOnly.FromDateTime(DateTime.UtcNow))
                    return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Resumption.FutureTermNotAllowed"));
                var previousLeave = await db.StudentStatusChanges.AsNoTracking()
                    .Where(x => x.StudentId == change.StudentId && x.State == StudentStatusChangeState.Approved &&
                        (x.Type == StudentStatusChangeType.Suspension || x.Type == StudentStatusChangeType.Enlistment) && x.AffectedTermId != null)
                    .OrderByDescending(x => x.ApprovedAt).Select(x => new { x.AffectedTerm!.StartDate })
                    .FirstOrDefaultAsync(token);
                if (previousLeave is null && targetClass.Id != change.Student.AdministrativeClassId)
                    return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Resumption.HistoryMissing"));
                if (previousLeave != null)
                {
                    if (resumptionTerm.StartDate < previousLeave.StartDate)
                        return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Resumption.TermBeforeSuspension"));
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
                if (targetClass is null || !ValidTargetClass(change.Type, originalClass, targetClass))
                    return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Review.TargetClassUnavailable"));
                if (change.Type == StudentStatusChangeType.MajorTransfer && targetClass.Major!.CollegeId != originalClass.Major!.CollegeId &&
                    (change.ReceivingCollegeReviewedAt is null || change.ReceivingCollegeId != targetClass.Major.CollegeId))
                    return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Review.ReceivingCollegeApprovalRequired"));
            }
            if (change.Type is StudentStatusChangeType.Suspension or StudentStatusChangeType.Withdrawal or StudentStatusChangeType.Enlistment or StudentStatusChangeType.Demotion or StudentStatusChangeType.ClassTransfer or StudentStatusChangeType.MajorTransfer)
            {
                if (change.AffectedTermId is null)
                    return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Review.TermMissing"));
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                if (await db.AcademicTerms.AnyAsync(x => x.Id == change.AffectedTermId &&
                        x.StartDate > today, token))
                    return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Review.FutureTermNotAllowed"));
                var impact = await GetCourseImpactAsync(change, token);
                if (impact.Any(x => x.Disposition == "ReviewRequired"))
                    return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Review.UnpublishedGrades"));
                if (impact.Any(x => x.Disposition == "ArchiveDraftGrade") && !request.AcknowledgeDraftGradeArchive)
                    return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Review.UnsubmittedGrades"));
                var excludedTaskIds = impact.Where(x => x.Disposition is "Remove" or "RemoveEmptyGrade" or "ArchiveDraftGrade")
                    .Select(x => x.TeachingTaskId).ToArray();
                var emptyGradeTaskIds = impact.Where(x => x.Disposition == "RemoveEmptyGrade")
                    .Select(x => x.TeachingTaskId).ToArray();
                var emptyGrades = await db.GradeRecords.Where(x => x.StudentId == change.StudentId &&
                    emptyGradeTaskIds.Contains(x.GradeSheet!.TeachingTaskId)).ToListAsync(token);
                db.GradeRecords.RemoveRange(emptyGrades);
                var draftGradeTaskIds = impact.Where(x => x.Disposition == "ArchiveDraftGrade")
                    .Select(x => x.TeachingTaskId).ToArray();
                var draftGrades = await db.GradeRecords.Include(x => x.GradeSheet)
                    .Include(x => x.ItemScores).ThenInclude(x => x.GradeItem)
                    .Where(x => x.StudentId == change.StudentId && draftGradeTaskIds.Contains(x.GradeSheet!.TeachingTaskId))
                    .ToListAsync(token);
                foreach (var grade in draftGrades)
                {
                    var snapshot = new
                    {
                        grade.RegularScore,
                        grade.FinalScore,
                        grade.TotalScore,
                        grade.GradePoint,
                        Result = grade.Result?.ToString(),
                        grade.IsPassed,
                        ExamStatus = grade.ExamStatus.ToString(),
                        grade.Notes,
                        Sheet = new
                        {
                            grade.GradeSheet!.RegularWeight,
                            grade.GradeSheet.FinalWeight,
                            EvaluationMethod = grade.GradeSheet.EvaluationMethod.ToString(),
                            Status = grade.GradeSheet.Status.ToString()
                        },
                        Items = grade.ItemScores.Select(x => new
                        {
                            x.GradeItemId,
                            Name = x.GradeItem!.Name,
                            x.GradeItem.Weight,
                            x.GradeItem.SortOrder,
                            SourceType = x.GradeItem.SourceType.ToString(),
                            x.Score
                        }).ToArray()
                    };
                    db.StudentStatusChangeGradeArchives.Add(new StudentStatusChangeGradeArchive
                    {
                        StudentStatusChangeId = change.Id,
                        StudentId = change.StudentId,
                        TeachingTaskId = grade.GradeSheet!.TeachingTaskId,
                        GradeSheetId = grade.GradeSheetId,
                        OriginalGradeRecordId = grade.Id,
                        ArchivedByUserId = scope.UserId,
                        ArchivedAt = reviewedAt,
                        SnapshotJson = JsonSerializer.Serialize(snapshot, new JsonSerializerOptions(JsonSerializerDefaults.Web))
                    });
                }
                db.GradeRecords.RemoveRange(draftGrades);
                var existingEffects = await db.StudentStatusChangeCourseEffects
                    .Where(x => x.StudentId == change.StudentId && excludedTaskIds.Contains(x.TeachingTaskId))
                    .Select(x => x.TeachingTaskId).ToListAsync(token);
                foreach (var taskId in excludedTaskIds.Except(existingEffects))
                    db.StudentStatusChangeCourseEffects.Add(new StudentStatusChangeCourseEffect
                    {
                        StudentStatusChangeId = change.Id,
                        StudentId = change.StudentId,
                        TeachingTaskId = taskId
                    });
                var enrollments = await db.CourseEnrollments.Where(x => x.StudentId == change.StudentId &&
                    (x.Status == CourseEnrollmentStatus.Enrolled || x.Status == CourseEnrollmentStatus.Waitlisted) &&
                    excludedTaskIds.Contains(x.CourseSelectionOffering!.TeachingTaskId)).ToListAsync(token);
                foreach (var enrollment in enrollments)
                {
                    if (enrollment.Status == CourseEnrollmentStatus.Waitlisted)
                    {
                        enrollment.Status = CourseEnrollmentStatus.Cancelled;
                        enrollment.WaitlistResolvedAt = reviewedAt;
                        enrollment.WaitlistResolutionReason = "因学籍异动退出";
                    }
                    else
                    {
                        releasedOfferingIds.Add(enrollment.CourseSelectionOfferingId);
                        enrollment.Status = CourseEnrollmentStatus.Withdrawn;
                        enrollment.WithdrawnAt = reviewedAt;
                    }
                }
                // Preserve historical and same-day experiment attendance. Future
                // bookings affected by the change are cancelled and seats released.
                var localToday = DateOnly.FromDateTime(reviewedAt.AddHours(8));
                var bookingTaskIds = change.Type is StudentStatusChangeType.Suspension or StudentStatusChangeType.Enlistment or StudentStatusChangeType.Withdrawal
                    ? impact.Select(x => x.TeachingTaskId).ToArray() : excludedTaskIds;
                var futureBookings = await db.ExperimentBookings.Include(x => x.ExperimentSession)
                    .Where(x => x.StudentId == change.StudentId && x.Status == ExperimentBookingStatus.Booked &&
                        x.ExperimentSession!.Status == ExperimentSessionStatus.Scheduled && x.ExperimentSession.SessionDate > localToday &&
                        bookingTaskIds.Contains(x.ExperimentProject!.TeachingTaskId))
                    .ToListAsync(token);
                var cancelledBookingIds = futureBookings.Select(x => x.Id).ToArray();
                var affectedSessionIds = futureBookings.Select(x => x.ExperimentSessionId).Distinct().ToArray();
                var remainingCounts = await db.ExperimentBookings.AsNoTracking()
                    .Where(x => affectedSessionIds.Contains(x.ExperimentSessionId) &&
                        x.Status == ExperimentBookingStatus.Booked && !cancelledBookingIds.Contains(x.Id))
                    .GroupBy(x => x.ExperimentSessionId).Select(group => new { SessionId = group.Key, Count = group.Count() })
                    .ToDictionaryAsync(x => x.SessionId, x => x.Count, token);
                foreach (var booking in futureBookings)
                {
                    db.StudentStatusChangeExperimentEffects.Add(new StudentStatusChangeExperimentEffect
                    {
                        StudentStatusChangeId = change.Id,
                        ExperimentBookingId = booking.Id,
                        ExperimentSessionId = booking.ExperimentSessionId,
                        StudentId = booking.StudentId,
                        CancelledAt = reviewedAt,
                        CancelledByUserId = scope.UserId,
                        Reason = "学籍异动终审自动取消"
                    });
                    booking.Status = ExperimentBookingStatus.Cancelled;
                    booking.CancelledAt = reviewedAt;
                    booking.ExperimentSession!.ReservedCount = remainingCounts.GetValueOrDefault(booking.ExperimentSessionId);
                }
                if (change.Type is StudentStatusChangeType.Demotion or StudentStatusChangeType.ClassTransfer or StudentStatusChangeType.MajorTransfer)
                {
                    var start = (await db.AcademicTerms.AsNoTracking().SingleAsync(x => x.Id == change.AffectedTermId, token)).StartDate;
                    var oldTargetTasks = await db.TeachingTasks.AsNoTracking().Where(x => x.AcademicTerm!.StartDate < start &&
                        x.Classes.Any(c => c.AdministrativeClassId == change.TargetClassId) &&
                        !db.GradeRecords.Any(g => g.StudentId == change.StudentId && g.GradeSheet!.TeachingTaskId == x.Id) &&
                        !db.StudentStatusChangeCourseEffects.Any(e => e.StudentId == change.StudentId && e.TeachingTaskId == x.Id))
                        .Select(x => x.Id).ToListAsync(token);
                    foreach (var taskId in oldTargetTasks)
                        db.StudentStatusChangeCourseEffects.Add(new StudentStatusChangeCourseEffect
                        { StudentStatusChangeId = change.Id, StudentId = change.StudentId, TeachingTaskId = taskId });
                    change.Student.AdministrativeClassId = change.TargetClassId!.Value;
                }
            }
            change.State = StudentStatusChangeState.Approved;
            change.Student!.Status = change.TargetStatus;
            change.ApprovedAt = reviewedAt;
        }
        else return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Review.ActionNotAllowed"));

        change.ReviewComment = request.Comment?.Trim();
        change.ReviewedAt = reviewedAt;
        db.StudentStatusChangeEvents.Add(new StudentStatusChangeEvent
        {
            StudentStatusChangeId = change.Id,
            FromState = fromState,
            ToState = change.State,
            ActorUserId = scope.UserId,
            OccurredAt = reviewedAt,
            Comment = change.ReviewComment
        });
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateConcurrencyException) { return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Application.StateChanged")); }
        if (releasedOfferingIds.Count > 0)
        {
            var offerings = await db.CourseSelectionOfferings
                .Include(x => x.CourseSelectionRound).ThenInclude(x => x!.EligibleGrades)
                .Include(x => x.TeachingTask).ThenInclude(x => x!.Course)
                .Where(x => releasedOfferingIds.Contains(x.Id)).ToListAsync(token);
            var selections = new CourseSelectionsController(db, currentUserDataScope);
            foreach (var offering in offerings)
                await selections.PromoteNextWaitlistedAsync(offering, token);
            await db.SaveChangesAsync(token);
        }
        return NoContent();
    }

    private async Task<List<CourseImpactItem>> GetCourseImpactAsync(StudentStatusChange change, CancellationToken token)
    {
        var term = await db.AcademicTerms.AsNoTracking().SingleAsync(x => x.Id == change.AffectedTermId, token);
        var studentId = change.StudentId;
        var classId = change.Student!.AdministrativeClassId;
        var isClassMove = change.Type is StudentStatusChangeType.Demotion or StudentStatusChangeType.ClassTransfer or StudentStatusChangeType.MajorTransfer;
        var targetClassId = change.TargetClassId;
        var tasks = await db.TeachingTasks.AsNoTracking()
            .Where(x => x.AcademicTerm!.StartDate >= term.StartDate &&
                (isClassMove
                ? x.Classes.Any(c => c.AdministrativeClassId == classId) &&
                  !x.Classes.Any(c => c.AdministrativeClassId == targetClassId)
                : x.Classes.Any(c => c.AdministrativeClassId == classId) ||
                 db.CourseEnrollments.Any(e => e.StudentId == studentId &&
                    e.CourseSelectionOffering!.TeachingTaskId == x.Id &&
                    (e.Status == CourseEnrollmentStatus.Enrolled || e.Status == CourseEnrollmentStatus.Waitlisted))))
            .Select(x => new { x.Id, x.Name, TermName = x.AcademicTerm!.Name })
            .ToListAsync(token);
        var ids = tasks.Select(x => x.Id).ToArray();
        var grades = await db.GradeRecords.AsNoTracking()
            .Where(x => x.StudentId == studentId && ids.Contains(x.GradeSheet!.TeachingTaskId))
            .Select(x => new
            {
                x.Id,
                x.GradeSheet!.TeachingTaskId,
                x.PublishedAt,
                SheetStatus = x.GradeSheet.Status,
                x.GradeSheet.RegularWeight,
                x.GradeSheet.FinalWeight,
                x.GradeSheet.EvaluationMethod,
                x.ExamStatus,
                x.RegularScore,
                x.FinalScore,
                x.TotalScore,
                x.GradePoint,
                x.IsPassed,
                x.Result,
                x.Notes,
                HasScores = x.ItemScores.Any(s => s.Score != null),
                HasSubmissions = x.ScoreSubmissions.Any() || x.SubmissionBatches.Any(),
                HasReferences = db.GradeModifications.Any(m => m.GradeRecordId == x.Id) ||
                    db.GradeAppeals.Any(a => a.GradeRecordId == x.Id) ||
                    db.MakeupExamEnrollments.Any(e => e.SourceGradeRecordId == x.Id)
            })
            .ToListAsync(token);
        var gradeIds = grades.Select(x => x.Id).ToArray();
        var itemScores = await db.GradeItemScores.AsNoTracking().Where(x => gradeIds.Contains(x.GradeRecordId))
            .Select(x => new { x.GradeRecordId, x.GradeItemId, Name = x.GradeItem!.Name, x.GradeItem.Weight, x.Score }).ToListAsync(token);
        var localToday = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(8));
        var futureBookingCounts = await db.ExperimentBookings.AsNoTracking()
            .Where(x => x.StudentId == studentId && x.Status == ExperimentBookingStatus.Booked &&
                x.ExperimentSession!.Status == ExperimentSessionStatus.Scheduled && x.ExperimentSession.SessionDate > localToday &&
                ids.Contains(x.ExperimentProject!.TeachingTaskId))
            .GroupBy(x => x.ExperimentProject!.TeachingTaskId)
            .Select(group => new { TaskId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(x => x.TaskId, x => x.Count, token);
        return tasks.Select(task =>
        {
            var records = grades.Where(x => x.TeachingTaskId == task.Id).ToArray();
            var disposition = records.Length == 0 ? "Remove" : records.All(x =>
                (x.PublishedAt != null || x.SheetStatus == GradeSheetStatus.Published) &&
                x.ExamStatus is GradeExamStatus.Normal or GradeExamStatus.Makeup or GradeExamStatus.Exempt &&
                (x.TotalScore != null || x.IsPassed != null || x.Result != null)) ? "KeepGrade" :
                records.All(x => x.PublishedAt == null &&
                    x.SheetStatus is GradeSheetStatus.Draft or GradeSheetStatus.Returned &&
                    x.ExamStatus == GradeExamStatus.Normal && x.RegularScore == null && x.FinalScore == null &&
                    x.TotalScore == null && x.GradePoint == null && x.IsPassed == null && x.Result == null &&
                    x.Notes == null && !x.HasScores && !x.HasSubmissions && !x.HasReferences)
                    ? "RemoveEmptyGrade" : records.All(x => x.PublishedAt == null &&
                        x.SheetStatus is GradeSheetStatus.Draft or GradeSheetStatus.Returned &&
                        !x.HasSubmissions && !x.HasReferences) ? "ArchiveDraftGrade" : "ReviewRequired";
            var grade = records.FirstOrDefault();
            var preview = grade is null ? null : new CourseImpactGrade(grade.RegularScore, grade.FinalScore,
                grade.TotalScore, grade.GradePoint, grade.Result?.ToString(), grade.IsPassed, grade.ExamStatus.ToString(), grade.Notes,
                grade.RegularWeight, grade.FinalWeight, grade.EvaluationMethod.ToString(),
                itemScores.Where(x => x.GradeRecordId == grade.Id)
                    .Select(x => new CourseImpactItemScore(x.GradeItemId, x.Name, x.Weight, x.Score)).ToArray());
            return new CourseImpactItem(task.Id, task.Name, task.TermName, disposition, preview, futureBookingCounts.GetValueOrDefault(task.Id));
        }).ToList();
    }

    [HttpPost("{id:guid}/cancel")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Cancel(Guid id, CancellationToken token)
    {
        var userId = currentUserDataScope.Current.UserId;
        var change = await db.StudentStatusChanges.FirstOrDefaultAsync(
            x => x.Id == id && x.Student!.UserId == userId, token);
        if (change is null) return NotFound();
        if (change.State != StudentStatusChangeState.Submitted)
            return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Application.WithdrawBeforeReviewOnly"));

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
        catch (DbUpdateConcurrencyException) { return ConflictProblem(SharedResourceText.Get("StudentStatusChanges.Application.StateChanged")); }
        return NoContent();
    }

    private IQueryable<StudentStatusChange> ScopedChanges()
    {
        var scope = currentUserDataScope.Current;
        var source = db.StudentStatusChanges.AsQueryable();
        if (scope.Scope == DataScope.All) return source;
        if (scope.Scope == DataScope.College)
            return source.Where(x =>
                (x.OriginalClass != null ? x.OriginalClass.Major!.CollegeId == scope.RestrictedCollegeId :
                x.Student!.AdministrativeClass!.Major!.CollegeId == scope.RestrictedCollegeId) ||
                scope.IsInRole(SystemRoles.CollegeAdmin) && x.Type == StudentStatusChangeType.MajorTransfer && x.TargetClass != null &&
                x.TargetClass.Major!.CollegeId == scope.RestrictedCollegeId &&
                (x.State == StudentStatusChangeState.CollegeApproved || x.State == StudentStatusChangeState.Approved || x.State == StudentStatusChangeState.Rejected));
        if (scope.Scope == DataScope.Class)
            return source.Where(x =>
                (x.OriginalClass != null ? x.OriginalClass.CounselorUserId :
                    x.Student!.AdministrativeClass!.CounselorUserId) == scope.UserId ||
                x.State == StudentStatusChangeState.Approved && x.TargetClass != null && x.TargetClass.CounselorUserId == scope.UserId);
        return scope.IsInRole(SystemRoles.Student)
            ? source.Where(x => x.Student!.UserId == scope.UserId)
            : source.Where(_ => false);
    }

    private IQueryable<Student> ScopedStudents()
    {
        var scope = currentUserDataScope.Current;
        if (!scope.IsInRole(SystemRoles.Counselor) && !scope.IsInRole(SystemRoles.CollegeAdmin) &&
            !scope.IsInRole(SystemRoles.AcademicAdmin) && !scope.IsInRole(SystemRoles.SuperAdmin))
            return db.Students.Where(_ => false);
        return scope.Scope switch
        {
            DataScope.All => db.Students,
            DataScope.College => db.Students.Where(x => x.AdministrativeClass!.Major!.CollegeId == scope.RestrictedCollegeId),
            DataScope.Class when scope.IsInRole(SystemRoles.Counselor) => db.Students.Where(x => x.AdministrativeClass!.CounselorUserId == scope.UserId),
            _ => db.Students.Where(_ => false)
        };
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

    private static bool ValidTargetClass(StudentStatusChangeType type, AdministrativeClass original, AdministrativeClass target) => type switch
    {
        StudentStatusChangeType.Resumption => target.MajorId == original.MajorId,
        StudentStatusChangeType.Demotion => target.MajorId == original.MajorId && target.Grade > original.Grade,
        StudentStatusChangeType.ClassTransfer => target.Id != original.Id && target.MajorId == original.MajorId && target.Grade == original.Grade,
        StudentStatusChangeType.MajorTransfer => target.MajorId != original.MajorId,
        _ => false
    };

    private ActionResult ConflictProblem(string detail) => Conflict(new ProblemDetails
    {
        Title = SharedResourceText.Get(localizer, "StudentStatusChanges.Errors.Title"),
        Detail = LocalizeStudentStatusChangeMessage(detail),
        Status = StatusCodes.Status409Conflict
    });

    private ActionResult ValidationProblem(string detail) =>
        base.ValidationProblem(detail: LocalizeStudentStatusChangeMessage(detail));

    private string LocalizeStudentStatusChangeMessage(string detail) =>
        StudentStatusChangesErrorKeys.TryGetValue(detail, out var key) ? SharedResourceText.Get(localizer, key) : detail;

}

public sealed record StudentStatusChangePage(
    IReadOnlyCollection<StudentStatusChangeListItem> Items,
    int Total,
    int Page,
    int PageSize,
    int ActionableTotal,
    int FinishedTotal);

public sealed record StudentStatusChangeListItem(
    Guid Id,
    Guid StudentId,
    string StudentNumber,
    string Name,
    string ClassName,
    string CollegeName,
    StudentStatusChangeType Type,
    StudentStatus OriginalStatus,
    StudentStatus TargetStatus,
    string Reason,
    StudentStatusChangeState State,
    string? ReviewComment,
    DateTime SubmittedAt,
    DateTime? ReviewedAt,
    DateTime? ApprovedAt,
    Guid? SubmittedByUserId,
    string? SubmittedByName,
    Guid? StudentUserId,
    Guid? AffectedTermId,
    string? AffectedTermName,
    string? OriginalClassName,
    string? TargetClassName,
    DateOnly? ServiceStartDate,
    DateOnly? DischargeDate,
    Guid OriginalCollegeId,
    Guid? TargetCollegeId,
    Guid? ReceivingCollegeId,
    Guid? ReceivingCollegeReviewerId,
    DateTime? ReceivingCollegeReviewedAt,
    string? ReceivingCollegeReviewComment);

public sealed record StudentStatusChangeRequest(
    StudentStatusChangeType Type,
    [Required, MinLength(10), MaxLength(1000)] string Reason,
    Guid? AffectedTermId = null,
    Guid? TargetClassId = null,
    DateOnly? ServiceStartDate = null,
    DateOnly? DischargeDate = null);

public sealed record CourseImpactItem(Guid TeachingTaskId, string TaskName, string TermName, string Disposition, CourseImpactGrade? Grade = null, int FutureExperimentBookings = 0);
public sealed record CourseImpactGrade(decimal? RegularScore, decimal? FinalScore, decimal? TotalScore, decimal? GradePoint,
    string? Result, bool? IsPassed, string ExamStatus, string? Notes, decimal RegularWeight, decimal FinalWeight,
    string EvaluationMethod, IReadOnlyCollection<CourseImpactItemScore> Items);
public sealed record CourseImpactItemScore(Guid GradeItemId, string Name, decimal Weight, decimal? Score);

public sealed record StudentStatusReviewRequest(
    bool Approved,
    [MaxLength(500)] string? Comment,
    bool AcknowledgeDraftGradeArchive = false);

public sealed record StudentStatusCorrectionRequest(
    StudentStatus ExpectedStatus, Guid ExpectedClassId, StudentStatus TargetStatus, Guid TargetClassId,
    [Required, MinLength(10), MaxLength(1000)] string Reason);

public sealed record StudentDischargeReportRequest(DateOnly DischargeDate, [MaxLength(500)] string? Notes);
public sealed record StudentExperimentCancellationRequest([Required, MinLength(10), MaxLength(500)] string Reason);
