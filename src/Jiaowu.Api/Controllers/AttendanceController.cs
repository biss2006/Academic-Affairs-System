using Jiaowu.Api.Modules.Attendance.Application.Commands;
using Jiaowu.Api.Modules.Attendance.Application;
using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.Approvals.Application;
using Jiaowu.Api.Modules.Approvals.Application.Commands;
using Jiaowu.Api.Modules.Attendance.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Jiaowu.Api.Modules.Grades.Application.Commands;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/attendance")]
public sealed class AttendanceController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private const string AttendanceRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin + "," +
        SystemRoles.Counselor + "," +
        SystemRoles.Teacher;

    private AttendanceTaskAccess TaskAccess => new(db, currentUserDataScope);
    private AttendanceSheetCommands Sheets => new(db, currentUserDataScope, TaskAccess);

    private ActionResult SheetResponse(SheetCommandResult result) => result switch
    {
        SheetCommandResult.Created created => Created(string.Empty, created.Value),
        SheetCommandResult.Imported imported => Ok(new { imported.Updated }),
        SheetCommandResult.Saved => NoContent(),
        SheetCommandResult.Missing => NotFound(),
        SheetCommandResult.Denied => Forbid(),
        SheetCommandResult.Conflict conflict => ConflictProblem(SharedResourceText.Get(conflict.ResourceKey)),
        _ => throw new InvalidOperationException()
    };

    private AttendanceListQueries Lists => new(db, currentUserDataScope);
    private AttendanceRecordQueries Records => new(db, currentUserDataScope);

    [HttpGet("my-tasks")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> GetMyTasks(
        Guid? academicTermId,
        string? keyword = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default,
        string? classKeyword = null) =>
        Ok(await Lists.GetMyTasks(academicTermId, keyword, page, pageSize, cancellationToken, classKeyword));

    [HttpGet("sheets")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> GetSheets(
        Guid teachingTaskId,
        string? keyword = null,
        AttendanceSheetStatus? status = null,
        AttendanceCheckInMethod? checkInMethod = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await Lists.GetSheets(teachingTaskId, keyword, status, checkInMethod, page, pageSize, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("sheets")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> CreateSheet(
        AttendanceSheetRequest request,
        CancellationToken cancellationToken) =>
        SheetResponse(await Sheets.CreateSheet(new CreateAttendanceSheet(
            request.TeachingTaskId, request.Name, request.AttendanceDate, request.Notes,
            request.CheckInMethod, request.CheckInDurationMinutes, request.TargetLatitude,
            request.TargetLongitude, request.LocationRadiusMeters, request.PeriodCount), cancellationToken));

    [HttpGet("sheets/{id:guid}")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> GetSheet(Guid id, CancellationToken cancellationToken)
    {
        var query = new AttendanceSheetQuery(db, currentUserDataScope, TaskAccess);
        var result = await query.GetSheet(id, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPut("sheets/{id:guid}/records")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> UpdateRecords(
        Guid id,
        AttendanceRecordsRequest request,
        CancellationToken cancellationToken) =>
        SheetResponse(await Sheets.UpdateRecords(id, request.Records.Select(
            item => new AttendanceEntry(item.StudentId, item.Status, item.Notes)), cancellationToken));

    [HttpPost("sheets/{id:guid}/import")]
    [Authorize(Roles = AttendanceRoles)]
    [TrackExcelImport("attendance", "sheet", "id")]
    public async Task<ActionResult> Import(
        Guid id,
        IFormFile file,
        CancellationToken cancellationToken) =>
        SheetResponse(await new AttendanceImportCommand(db, TaskAccess).Import(id,
            ct => ExcelWorkbookHelper.ReadAsync(file, new HashSet<string> { "学号", "考勤状态" }, ct),
            cancellationToken));

    [HttpGet("sheets/{id:guid}/export.xlsx")]
    [Authorize(Roles = AttendanceRoles)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> Export(Guid id, CancellationToken cancellationToken)
    {
        var result = await new AttendanceExportQuery(db, currentUserDataScope).Export(id, cancellationToken);
        return result is { } file ? File(file.Bytes, ExcelWorkbookHelper.ContentType, file.Name) : NotFound();
    }

    [HttpGet("tasks/{teachingTaskId:guid}/statistics")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> GetTaskStatistics(
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        var statistics = await new AttendanceStatisticsQuery(db, currentUserDataScope).LoadTaskStatisticsAsync(
            teachingTaskId,
            cancellationToken);
        return statistics is null ? NotFound() : Ok(statistics);
    }

    [HttpGet("tasks/{teachingTaskId:guid}/statistics.xlsx")]
    [Authorize(Roles = AttendanceRoles)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportTaskStatistics(
        Guid teachingTaskId,
        CancellationToken cancellationToken)
    {
        var statistics = await new AttendanceStatisticsQuery(db, currentUserDataScope).LoadTaskStatisticsAsync(
            teachingTaskId,
            cancellationToken);
        if (statistics is null) return NotFound();

        var bytes = AttendanceStatisticsWorkbook.CreateStatisticsWorkbook(statistics);
        return File(
            bytes,
            ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.CourseAttendanceStatistics"), ".xlsx", statistics.Course.TaskNumber));
    }

    [HttpPost("sheets/{id:guid}/submit")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> Submit(Guid id, CancellationToken cancellationToken) =>
        SheetResponse(await Sheets.Submit(id, cancellationToken));

    [HttpPost("sheets/{id:guid}/close-check-in")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> CloseCheckIn(
        Guid id,
        CancellationToken cancellationToken) =>
        SheetResponse(await Sheets.CloseCheckIn(id, cancellationToken));

    private CheckInQueries CheckIns => new(db, TaskAccess);

    private ActionResult CheckInResponse(CheckInResult result) => result switch
    {
        CheckInResult.Data data => Ok(data.Value),
        CheckInResult.Missing => NotFound(),
        CheckInResult.Denied => Forbid(),
        CheckInResult.Conflict conflict => ConflictProblem(conflict.Detail),
        _ => throw new InvalidOperationException()
    };

    [HttpGet("sheets/{id:guid}/qr-challenge")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> GetQrChallenge(
        Guid id,
        CancellationToken cancellationToken) =>
        CheckInResponse(await CheckIns.GetQrChallenge(id, cancellationToken));

    // ═══════════════ Student endpoints ═══════════════

    [HttpGet("check-in-info")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetCheckInInfo(
        [FromQuery, MaxLength(64)] string token,
        CancellationToken cancellationToken) =>
        CheckInResponse(await CheckIns.GetCheckInInfo(token, cancellationToken));

    [HttpGet("open-check-ins")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetOpenCheckIns(
        CancellationToken cancellationToken) =>
        CheckInResponse(await CheckIns.GetOpenCheckIns(cancellationToken));

    [HttpPost("check-in")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> CheckIn(
        AttendanceCheckInRequest request,
        CancellationToken cancellationToken)
    {
        var context = ControllerContext.HttpContext;
        var input = new CheckInInput(
            request.AttendanceSheetId, request.Token, request.Latitude, request.Longitude,
            request.AccuracyMeters, request.DeviceId, request.DevicePlatform,
            context?.Connection.RemoteIpAddress?.ToString(), context?.Request.Headers.UserAgent.ToString());
        var command = new CheckInCommand(db, TaskAccess, localizer);
        return CheckInResponse(await command.CheckIn(input, cancellationToken));
    }

    [HttpGet("my-records")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyRecords(
        Guid? academicTermId,
        CancellationToken cancellationToken) =>
        RecordResponse(await Records.GetMyRecords(academicTermId, cancellationToken));

    [HttpPost("records/appeal")]
    [Authorize(Roles = SystemRoles.Student)]
    [ApprovalWindow("AttendanceAppeal")]
    public async Task<ActionResult> SubmitAppeal(
        AttendanceAppealRequest request,
        CancellationToken cancellationToken) =>
        SheetResponse(await new SubmitAttendanceAppeal(db, TaskAccess)
            .Submit(request.AttendanceSheetId, request.Reason, cancellationToken));

    // ═══════════════ Counselor endpoints ═══════════════

    [HttpGet("counselor-records")]
    [Authorize(Roles = SystemRoles.Counselor)]
    public async Task<ActionResult> GetCounselorRecords(
        Guid? academicTermId,
        Guid? classId,
        bool? withAppeal,
        CancellationToken cancellationToken) =>
        RecordResponse(await Records.GetCounselorRecords(academicTermId, classId, withAppeal, cancellationToken));

    private ActionResult RecordResponse(AttendanceRecordResult result) => result switch
    {
        AttendanceRecordResult.Missing => NotFound(),
        AttendanceRecordResult.Denied => Forbid(),
        AttendanceRecordResult.Records records => Ok(records.Items),
        AttendanceRecordResult.Conflict conflict => ConflictProblem(SharedResourceText.Get(conflict.ResourceKey)),
        _ => throw new InvalidOperationException()
    };

    [HttpPost("appeals/{attendanceSheetId:guid}/{studentId:guid}/review")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> ReviewAppeal(
        Guid attendanceSheetId,
        Guid studentId,
        AttendanceAppealReviewRequest request,
        CancellationToken cancellationToken) =>
        this.ApprovalResponse(await new AttendanceAppealCommand(db, currentUserDataScope.Current)
            .ReviewAsync(attendanceSheetId, studentId, request.Approve, request.Comment, cancellationToken), ConflictProblem);

    [HttpDelete("sheets/{id:guid}")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        SheetResponse(await Sheets.Delete(id, cancellationToken));

    [HttpPut("sheets/{id:guid}/period-count")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> SetPeriodCount(Guid id, AttendancePeriodCountRequest request, CancellationToken ct) =>
        SheetResponse(await Sheets.SetPeriodCount(id, request.PeriodCount, ct));

    [HttpGet("tasks/{taskId:guid}/exam-eligibility")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> GetExamEligibility(Guid taskId, CancellationToken ct) =>
        RecordResponse(await new ExamEligibilityQuery(db, currentUserDataScope, TaskAccess).Get(taskId, ct));

    [HttpPut("tasks/{taskId:guid}/exam-eligibility/{studentId:guid}")]
    [Authorize(Roles = AttendanceRoles)]
    public async Task<ActionResult> ReviewExamEligibility(Guid taskId, Guid studentId, ExamEligibilityReviewRequest request, CancellationToken ct) =>
        SheetResponse(await new ExamEligibilityCommand(db, currentUserDataScope, TaskAccess, new EligibilityGradeChange(db))
            .Review(taskId, studentId, request.Cancelled, request.Comment, ct));

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get(localizer, "Attendance.Errors.Title"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });

}

public sealed record AttendanceSheetRequest(
    Guid TeachingTaskId,
    [MaxLength(120)] string Name,
    DateTime AttendanceDate,
    [MaxLength(500)] string? Notes,
    AttendanceCheckInMethod? CheckInMethod,
    [Range(1, 180)] int? CheckInDurationMinutes,
    [Range(-90, 90)] decimal? TargetLatitude,
    [Range(-180, 180)] decimal? TargetLongitude,
    [Range(20, 1000)] int? LocationRadiusMeters,
    [Range(1, 24)] int PeriodCount = 1);

public sealed record AttendancePeriodCountRequest([Range(1, 24)] int PeriodCount);
public sealed record ExamEligibilityReviewRequest(bool Cancelled, [MaxLength(500)] string? Comment);

public sealed record AttendanceRecordsRequest(
    IReadOnlyCollection<AttendanceRecordRequest> Records);

public sealed record AttendanceRecordRequest(
    Guid StudentId,
    AttendanceStatus Status,
    [MaxLength(300)] string? Notes);

public sealed record AttendanceAppealRequest(
    Guid AttendanceSheetId,
    [Required, MaxLength(500)] string Reason);

public sealed record AttendanceAppealReviewRequest(
    bool Approve,
    [MaxLength(300)] string? Comment);

public sealed record AttendanceCheckInRequest(
    Guid? AttendanceSheetId,
    [MaxLength(64)] string? Token,
    [Range(-90, 90)] decimal? Latitude,
    [Range(-180, 180)] decimal? Longitude,
    [Range(0, 5000)] double? AccuracyMeters,
    [MaxLength(128)] string? DeviceId = null,
    [MaxLength(32)] string? DevicePlatform = null);
