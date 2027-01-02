using Jiaowu.Api.Modules.CourseSelection.Contracts;
using Jiaowu.Api.Modules.CourseSelection.Application.Queries;
using Jiaowu.Api.Modules.CourseSelection.Application;
using Jiaowu.Api.Modules.CourseSelection.Application.Commands;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/course-selections")]
public sealed class CourseSelectionsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IStringLocalizer<SharedResource>? localizer = null) : ControllerBase
{
    private readonly EnrollmentAccess enrollmentAccess = new(db, currentUserDataScope);
    private readonly EnrollmentPolicy enrollmentPolicy = new(db);
    private StudentSelectionQueries StudentQueries => new(db, enrollmentAccess, enrollmentPolicy);
    private WaitlistService Waitlist => new(db, enrollmentPolicy);
    private StudentEnrollmentCommands StudentCommands => new(db, enrollmentAccess, enrollmentPolicy, Waitlist, localizer);
    private RosterCommands Roster => new(db, currentUserDataScope, enrollmentAccess, enrollmentPolicy, Waitlist);
    private ConfigurationCommands Configuration => new(db, currentUserDataScope, enrollmentAccess);
    private ConfigurationQueries Options => new(db, currentUserDataScope, enrollmentAccess);
    private EnrollmentQueries Enrollments => new(db, currentUserDataScope);
    private TeachingRosterQueries Teaching => new(db, currentUserDataScope);
    private MoodleRosterExport Moodle => new(db, currentUserDataScope, Teaching);
    private RosterQueries Rosters => new(db, currentUserDataScope);

    private ActionResult ConfigurationResponse(ConfigurationResult result) => result switch
    {
        ConfigurationResult.Missing => NotFound(),
        ConfigurationResult.Invalid invalid => ValidationProblem(invalid.Detail),
        ConfigurationResult.Conflict conflict => ConflictProblem(conflict.Detail),
        ConfigurationResult.Created created => Created(string.Empty, new { id = created.Id }),
        ConfigurationResult.Saved => NoContent(),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    private ActionResult RosterResponse(RosterResult result) => result switch
    {
        RosterResult.Missing => NotFound(),
        RosterResult.Forbidden => Forbid(),
        RosterResult.Conflict conflict => ConflictProblem(conflict.Detail),
        RosterResult.Data data => Ok(data.Value),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    private ActionResult EnrollmentResponse(EnrollmentResult result) => result switch
    {
        EnrollmentResult.Missing => NotFound(),
        EnrollmentResult.Forbidden => Forbid(),
        EnrollmentResult.Invalid invalid => ValidationProblem(invalid.Detail),
        EnrollmentResult.Conflict conflict => ConflictProblem(conflict.Detail),
        EnrollmentResult.Enrolled enrolled => Created(string.Empty, enrolled),
        EnrollmentResult.Waitlisted waitlisted => Accepted(waitlisted),
        EnrollmentResult.Cancelled => NoContent(),
        EnrollmentResult.Withdrawn or EnrollmentResult.Removed or EnrollmentResult.RosterUpdated
            or EnrollmentResult.Closed => Ok(result),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    private const string RoundManagers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin;

    private const string OfferingManagers =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin;

    private const string SelectionUsers =
        OfferingManagers + "," +
        SystemRoles.Student;

    private const string RosterReaders =
        OfferingManagers + "," +
        SystemRoles.Teacher;

    [HttpGet("enrollments")]
    [Authorize(Roles = OfferingManagers)]
    public async Task<ActionResult> GetEnrollments(
        [FromQuery] CourseEnrollmentQuery query,
        CancellationToken cancellationToken) =>
        Ok(await Enrollments.GetEnrollments(query, cancellationToken));

    [HttpGet("enrollments/export-columns")]
    [Authorize(Roles = OfferingManagers)]
    public IActionResult EnrollmentExportColumns(bool student = false) => Ok(student ? EnrollmentExport.StudentEnrollmentExportHeaders : EnrollmentExport.EnrollmentExportHeaders);

    [HttpGet("enrollments/export.xlsx")]
    [Authorize(Roles = OfferingManagers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportEnrollments(
        [FromQuery] CourseEnrollmentQuery query,
        CancellationToken cancellationToken, string? columns = null, string? format = null)
    {
        var rows = await EnrollmentExport.RowsAsync(Enrollments.Export(query, byStudent: false).AsAsyncEnumerable(), cancellationToken);
        return TabularExport.Create(this, SharedResourceText.Get("Exports.Sheets.StudentCourseEnrollments"), EnrollmentExport.EnrollmentExportHeaders, rows, columns, format);
    }

    [HttpGet("enrollments/students")]
    [Authorize(Roles = OfferingManagers)]
    public async Task<ActionResult> GetStudentEnrollmentSummaries(
        [FromQuery] CourseEnrollmentQuery query,
        CancellationToken cancellationToken) =>
        Ok(await Enrollments.GetStudentEnrollmentSummaries(query, cancellationToken));

    [HttpGet("enrollments/students/export.xlsx")]
    [Authorize(Roles = OfferingManagers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportStudentEnrollmentSummaries(
        [FromQuery] CourseEnrollmentQuery query,
        CancellationToken cancellationToken, string? columns = null, string? format = null)
    {
        var rows = await EnrollmentExport.SummariesAsync(Enrollments.Export(query, byStudent: true).AsAsyncEnumerable(), cancellationToken);
        return TabularExport.Create(this, SharedResourceText.Get("Exports.Sheets.StudentEnrollmentSummary"), EnrollmentExport.StudentEnrollmentExportHeaders, rows, columns, format);
    }

    [HttpGet("rounds")]
    [Authorize(Roles = SelectionUsers)]
    public async Task<ActionResult> GetRounds(
        Guid? academicTermId,
        CancellationToken cancellationToken) =>
        Ok(await Options.GetRounds(academicTermId, cancellationToken));

    [HttpGet("configuration-options")]
    [Authorize(Roles = RoundManagers)]
    public async Task<ActionResult> GetConfigurationOptions(
        CancellationToken cancellationToken) =>
        Ok(await Options.GetConfigurationOptions(cancellationToken));

    [HttpPost("rounds")]
    [Authorize(Roles = RoundManagers)]
    public async Task<ActionResult> CreateRound(
        CourseSelectionRoundRequest request,
        CancellationToken cancellationToken) =>
        ConfigurationResponse(await Configuration.CreateRound(request, cancellationToken));

    [HttpPut("rounds/{id:guid}")]
    [Authorize(Roles = RoundManagers)]
    public async Task<ActionResult> UpdateRound(
        Guid id,
        CourseSelectionRoundRequest request,
        CancellationToken cancellationToken) =>
        ConfigurationResponse(await Configuration.UpdateRound(id, request, cancellationToken));

    [HttpDelete("rounds/{id:guid}")]
    [Authorize(Roles = RoundManagers)]
    public async Task<ActionResult> DeleteRound(Guid id, CancellationToken cancellationToken) =>
        ConfigurationResponse(await Configuration.DeleteRound(id, cancellationToken));

    [HttpPost("rounds/{id:guid}/open")]
    [Authorize(Roles = RoundManagers)]
    public async Task<ActionResult> OpenRound(Guid id, CancellationToken cancellationToken) =>
        ConfigurationResponse(await Configuration.OpenRound(id, cancellationToken));

    [HttpPost("rounds/{id:guid}/close")]
    [Authorize(Roles = RoundManagers)]
    public async Task<ActionResult> CloseRound(Guid id, CancellationToken cancellationToken) =>
        EnrollmentResponse(await new CloseRoundCommand(db).CloseRound(id, cancellationToken));

    [HttpGet("rounds/{roundId:guid}/demand")]
    [Authorize(Roles = OfferingManagers)]
    public async Task<ActionResult> GetDemand(Guid roundId, bool waitingOnly, CancellationToken cancellationToken,
        [FromQuery, System.ComponentModel.DataAnnotations.Range(1, int.MaxValue / SelectionDemand.PageSize)] int page = 1) =>
        Ok(await new SelectionDemand(db, enrollmentAccess).ReadAsync(roundId, waitingOnly, page, cancellationToken));

    [HttpGet("rounds/{roundId:guid}/demand.xlsx")]
    [Authorize(Roles = OfferingManagers)]
    public async Task<ActionResult> ExportDemand(Guid roundId, bool waitingOnly, CancellationToken cancellationToken)
    {
        var report = await new SelectionDemand(db, enrollmentAccess).ReadAsync(roundId, waitingOnly, null, cancellationToken);
        if (report.Total > SelectionDemand.ExportLimit || report.Items.Count > SelectionDemand.ExportLimit)
            return ValidationProblem(SharedResourceText.Get("CourseSelection.Demand.ExportLimit", SelectionDemand.ExportLimit));
        return File(SelectionDemand.Export(report), ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.SelectionDemand"), ".xlsx", roundId.ToString("N")));
    }

    [HttpGet("rounds/{roundId:guid}/offerings")]
    [Authorize(Roles = OfferingManagers)]
    public async Task<ActionResult> GetOfferings(
        Guid roundId,
        CancellationToken cancellationToken) =>
        Ok(await Options.GetOfferings(roundId, cancellationToken));

    [HttpPost("rounds/{roundId:guid}/offerings")]
    [Authorize(Roles = OfferingManagers)]
    public async Task<ActionResult> CreateOffering(
        Guid roundId,
        CourseSelectionOfferingRequest request,
        CancellationToken cancellationToken) =>
        ConfigurationResponse(await Configuration.CreateOffering(roundId, request, cancellationToken));

    [HttpPut("rounds/{roundId:guid}/offerings/{id:guid}")]
    [Authorize(Roles = OfferingManagers)]
    public async Task<ActionResult> UpdateOffering(
        Guid roundId,
        Guid id,
        CourseSelectionOfferingRequest request,
        CancellationToken cancellationToken) =>
        ConfigurationResponse(await Configuration.UpdateOffering(roundId, id, request, cancellationToken));

    [HttpDelete("rounds/{roundId:guid}/offerings/{id:guid}")]
    [Authorize(Roles = OfferingManagers)]
    public async Task<ActionResult> DeleteOffering(
        Guid roundId,
        Guid id,
        CancellationToken cancellationToken) =>
        ConfigurationResponse(await Configuration.DeleteOffering(roundId, id, cancellationToken));

    [HttpGet("offerings/{id:guid}/roster")]
    [Authorize(Roles = RosterReaders)]
    public async Task<ActionResult> GetRoster(
        Guid id,
        string? keyword = null,
        int? grade = null,
        Guid? majorId = null,
        Guid? administrativeClassId = null,
        int studentPage = 1,
        int studentPageSize = 20,
        int waitlistPage = 1,
        int waitlistPageSize = 20,
        CancellationToken cancellationToken = default) =>
        RosterResponse(await Rosters.GetRoster(id, keyword, grade, majorId, administrativeClassId,
            studentPage, studentPageSize, waitlistPage, waitlistPageSize, cancellationToken));

    [HttpGet("offerings/{id:guid}/eligible-students")]
    [Authorize(Roles = OfferingManagers)]
    public async Task<ActionResult> GetEligibleStudents(
        Guid id,
        string? keyword = null,
        int page = 1,
        int pageSize = 20,
        bool forceMode = false,
        CancellationToken cancellationToken = default) =>
        RosterResponse(await Rosters.GetEligibleStudents(id, keyword, page, pageSize, forceMode, cancellationToken));

    [HttpPost("offerings/{id:guid}/admin-enrollments")]
    [Authorize(Roles = RoundManagers)]
    public async Task<ActionResult> AdminEnroll(
        Guid id,
        AdminEnrollmentRequest request,
        CancellationToken cancellationToken) =>
        EnrollmentResponse(await Roster.AdminEnroll(id, request.StudentIds, cancellationToken));

    [HttpPost("offerings/{offeringId:guid}/force-enroll")]
    [Authorize(Roles = OfferingManagers)]
    public async Task<ActionResult> ForceEnroll(
        Guid offeringId,
        ForceEnrollmentRequest request,
        CancellationToken cancellationToken) =>
        EnrollmentResponse(await Roster.ForceEnroll(offeringId, request.StudentIds, cancellationToken));

    [HttpDelete("offerings/{offeringId:guid}/admin-enrollments/{enrollmentId:guid}")]
    [Authorize(Roles = RoundManagers)]
    public async Task<ActionResult> AdminWithdraw(
        Guid offeringId,
        Guid enrollmentId,
        CancellationToken cancellationToken) =>
        EnrollmentResponse(await Roster.AdminWithdraw(offeringId, enrollmentId, cancellationToken));

    [HttpDelete("offerings/{offeringId:guid}/waitlist/{enrollmentId:guid}")]
    [Authorize(Roles = OfferingManagers)]
    public async Task<ActionResult> AdminCancelWaitlist(
        Guid offeringId,
        Guid enrollmentId,
        CancellationToken cancellationToken) =>
        EnrollmentResponse(await Roster.AdminCancelWaitlist(offeringId, enrollmentId, cancellationToken));

    [HttpGet("student/options")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetStudentOptions(
        Guid roundId,
        CancellationToken cancellationToken)
    {
        var (status, options) = await StudentQueries.GetOptionsAsync(roundId, cancellationToken);
        return status switch
        {
            OptionsStatus.ProfileMissing => ProfileNotFound(),
            OptionsStatus.RoundMissing => NotFound(),
            OptionsStatus.Forbidden => Forbid(),
            OptionsStatus.Available when options is not null => Ok(options),
            _ => throw new InvalidOperationException()
        };
    }

    [HttpGet("student/enrollments")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetStudentEnrollments(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var records = await StudentQueries.GetEnrollmentsAsync(academicTermId, cancellationToken);
        return records is null ? ProfileNotFound() : Ok(records);
    }

    [HttpPost("student/enrollments")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Enroll(
        StudentEnrollmentRequest request,
        CancellationToken cancellationToken) =>
        EnrollmentResponse(await StudentCommands.Enroll(request.OfferingId, cancellationToken));

    [HttpPost("student/enrollments/{id:guid}/swap")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Swap(Guid id, StudentEnrollmentRequest request, CancellationToken cancellationToken) =>
        EnrollmentResponse(await StudentCommands.Enroll(request.OfferingId, cancellationToken, id));

    [HttpPost("student/waitlist")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> JoinWaitlist(
        StudentEnrollmentRequest request,
        CancellationToken cancellationToken) =>
        EnrollmentResponse(await StudentCommands.JoinWaitlist(request.OfferingId, cancellationToken));

    [HttpDelete("student/enrollments/{id:guid}")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Withdraw(Guid id, CancellationToken cancellationToken) =>
        EnrollmentResponse(await StudentCommands.Withdraw(id, cancellationToken));

    [HttpGet("my-offerings")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<ActionResult> GetMyOfferings(
        Guid? academicTermId,
        CancellationToken cancellationToken) =>
        Ok(await Teaching.GetMyOfferings(academicTermId, cancellationToken));

    [HttpGet("my-moodle-courses")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyMoodleCourses(Guid academicTermId, CancellationToken cancellationToken)
    {
        var courses = await StudentQueries.GetMoodleCoursesAsync(academicTermId, cancellationToken);
        return courses is null ? ProfileNotFound() : Ok(courses);
    }

    [HttpGet("my-teaching-tasks")]
    [Authorize(Roles = SystemRoles.Teacher + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> GetMyTeachingTasks(
        Guid? academicTermId,
        CancellationToken cancellationToken) =>
        Ok(await Teaching.GetMyTeachingTasks(academicTermId, cancellationToken));

    [HttpGet("teaching-tasks/{id:guid}/roster")]
    [Authorize(Roles = SystemRoles.Teacher + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> GetTeachingTaskRoster(
        Guid id,
        CancellationToken cancellationToken)
    {
        var roster = await Teaching.LoadAsync(id, cancellationToken);
        if (roster is null) return NotFound();
        var (task, students) = roster.Value;
        return Ok(new TeachingTaskRoster(task.Id, task.TaskNumber, task.TaskName, task.CourseCode,
            task.CourseName, task.Capacity, students));
    }

    [HttpGet("teaching-tasks/roster/export-columns")]
    [Authorize(Roles = SystemRoles.Teacher + "," + SystemRoles.SuperAdmin)]
    public IActionResult RosterExportColumns() => Ok(TeachingRosterExport.Headers);

    [HttpGet("teaching-tasks/{id:guid}/roster/export.xlsx")]
    [Authorize(Roles = SystemRoles.Teacher + "," + SystemRoles.SuperAdmin)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportTeachingTaskRoster(
        Guid id,
        CancellationToken cancellationToken, string? columns = null, string? format = null)
    {
        var roster = await Teaching.LoadAsync(id, cancellationToken);
        if (roster is null) return NotFound();
        var (task, students) = roster.Value;
        var rows = TeachingRosterExport.Rows(task, students);
        if (columns is not null || format is not null)
            return TabularExport.Create(this, SharedResourceText.Get("Exports.FileNames.ClassRoster"), TeachingRosterExport.Headers, rows, columns, format);
        var bytes = ExcelWorkbookHelper.Create(
            SharedResourceText.Get("Exports.FileNames.ClassRoster"),
            TeachingRosterExport.Headers,
            rows);
        return File(
            bytes,
            ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.ClassRoster"), ".xlsx", task.TaskNumber));
    }

    private ActionResult MoodleResponse(MoodleExportResult result) => result switch
    {
        MoodleExportResult.Missing => NotFound(),
        MoodleExportResult.Forbidden => Forbid(),
        MoodleExportResult.Invalid error => BadRequest(new ProblemDetails { Detail = error.Detail, Status = 400 }),
        MoodleExportResult.Download file => File(file.Content, "text/csv; charset=utf-8",
            DownloadFileName.Export(SharedResourceText.Get(file.TitleKey), ".csv", file.Code)),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    [HttpGet("teaching-tasks/{id:guid}/roster/moodle.csv")]
    [Authorize(Roles = SystemRoles.Teacher + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> ExportMoodleRoster(Guid id, [FromQuery] string courseShortName,
        [FromQuery] string? groupName, [FromQuery] bool includeTeachers, [FromQuery] string? teacherRole, CancellationToken cancellationToken) =>
        MoodleResponse(await Moodle.ForTaskAsync(id, courseShortName, groupName, includeTeachers, teacherRole, cancellationToken));

    [HttpGet("courses/{courseId:guid}/roster/moodle.csv")]
    [Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.CollegeAdmin)]
    public async Task<ActionResult> ExportCourseMoodleRoster(Guid courseId, Guid academicTermId, string courseShortName,
        bool includeTeachers, string? teacherRole, CancellationToken cancellationToken) =>
        MoodleResponse(await Moodle.ForCourseAsync(courseId, academicTermId, courseShortName, includeTeachers, teacherRole, cancellationToken));

    [HttpGet("offerings/{id:guid}/roster/export.xlsx")]
    [Authorize(Roles = RosterReaders)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportRoster(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await Rosters.ExportRoster(id, cancellationToken);
        if (result is not RosterResult.Workbook workbook) return RosterResponse(result);
        return File(workbook.Bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.EnrollmentRoster"), ".xlsx", workbook.TaskNumber));
    }

    private ActionResult ProfileNotFound() =>
        ConflictProblem(SharedResourceText.Get("CourseSelection.Errors.TheCurrentAccountIsNotLinkedToAnActiveStudentRecordContactAcademicAdministration"));

    private ActionResult ValidationProblem(string detail) => base.ValidationProblem(detail: detail);

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get(localizer, "CourseSelection.Errors.OperationFailedTitle"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });
}
