using Jiaowu.Api.Modules.CourseSelection.Contracts;
using Jiaowu.Api.Modules.CourseSelection.Application.Queries;
using Jiaowu.Api.Modules.CourseSelection.Application;
using Jiaowu.Api.Modules.CourseSelection.Application.Commands;
using System.Text;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.CourseSelection;
using Jiaowu.Api.Infrastructure.Excel;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Teaching;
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
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var offeringsQuery = db.CourseSelectionOfferings.AsNoTracking()
            .Where(x =>
                x.TeachingTask!.Teachers.Any(t =>
                    t.Teacher!.UserId == userId) &&
                x.CourseSelectionRound!.Status != CourseSelectionRoundStatus.Draft);
        if (academicTermId.HasValue)
            offeringsQuery = offeringsQuery.Where(x =>
                x.CourseSelectionRound!.AcademicTermId == academicTermId);
        var offerings = await offeringsQuery
            .OrderByDescending(x => x.CourseSelectionRound!.AcademicTerm!.StartDate)
            .ThenBy(x => x.TeachingTask!.Course!.Code)
            .Select(x => new
            {
                x.Id,
                x.TeachingTaskId,
                x.TeachingTask!.TaskNumber,
                TaskName = x.TeachingTask.Name,
                x.TeachingTask.AcademicTermId,
                TermName = x.TeachingTask.AcademicTerm!.Name,
                CourseCode = x.TeachingTask.Course!.Code,
                CourseName = x.TeachingTask.Course.Name,
                RoundName = x.CourseSelectionRound!.Name,
                x.Capacity,
                EnrolledCount = x.Enrollments.Count(e =>
                    e.Status == CourseEnrollmentStatus.Enrolled),
                RoundStatus = x.CourseSelectionRound.Status
            })
            .ToListAsync(cancellationToken);
        return Ok(offerings);
    }

    [HttpGet("my-moodle-courses")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetMyMoodleCourses(Guid academicTermId, CancellationToken cancellationToken)
    {
        var student = await enrollmentAccess.CurrentStudentAsync(cancellationToken);
        if (student is null) return ProfileNotFound();
        var taskIds = TeachingTaskRosterQuery.TaskIdsForStudent(db, student.Id);
        var courses = await db.TeachingTasks.AsNoTracking()
            .Where(x => x.AcademicTermId == academicTermId && x.Status == TeachingTaskStatus.Published &&
                x.MoodleCourseUrl != null && taskIds.Contains(x.Id))
            .OrderBy(x => x.Course!.Code).ThenBy(x => x.TaskNumber)
            .Select(x => new { x.Id, x.TaskNumber, TaskName = x.Name, CourseName = x.Course!.Name, x.MoodleCourseUrl })
            .ToListAsync(cancellationToken);
        return Ok(courses);
    }

    [HttpGet("my-teaching-tasks")]
    [Authorize(Roles = SystemRoles.Teacher + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> GetMyTeachingTasks(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var isSuperAdmin = currentUserDataScope.Current.IsInRole(SystemRoles.SuperAdmin);
        var source = db.TeachingTasks.AsNoTracking()
            .Where(x =>
                (x.Status == TeachingTaskStatus.Published ||
                 x.Status == TeachingTaskStatus.Closed) &&
                (isSuperAdmin || x.Teachers.Any(item => item.Teacher!.UserId == userId)));
        if (academicTermId.HasValue)
            source = source.Where(x => x.AcademicTermId == academicTermId);

        var interruptedPairs = TeachingTaskRosterQuery.InterruptedPairs(db);
        return Ok(await source
            .OrderByDescending(x => x.AcademicTerm!.StartDate)
            .ThenBy(x => x.Course!.Code)
            .ThenBy(x => x.TaskNumber)
            .Select(x => new
            {
                x.Id,
                x.TaskNumber,
                TaskName = x.Name,
                x.MoodleCourseUrl,
                x.Status,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                CourseCode = x.Course!.Code,
                CourseName = x.Course.Name,
                x.Capacity,
                StudentCount = db.Students.Count(student =>
                    student.Status == StudentStatus.Active &&
                    !db.StudentStatusChangeCourseEffects.Any(effect => effect.StudentId == student.Id && effect.TeachingTaskId == x.Id) &&
                    !interruptedPairs.Any(pair => pair.StudentId == student.Id && pair.TeachingTaskId == x.Id) &&
                    (x.Classes.Any(assignment =>
                         assignment.AdministrativeClassId ==
                         student.AdministrativeClassId) ||
                    db.CourseEnrollments.Any(enrollment =>
                        enrollment.StudentId == student.Id &&
                        enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                        enrollment.CourseSelectionOffering!.TeachingTaskId == x.Id)))
            })
            .ToListAsync(cancellationToken));
    }

    [HttpGet("teaching-tasks/{id:guid}/roster")]
    [Authorize(Roles = SystemRoles.Teacher + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> GetTeachingTaskRoster(
        Guid id,
        CancellationToken cancellationToken)
    {
        var task = await GetAssignedTeachingTaskAsync(id, cancellationToken);
        if (task is null) return NotFound();

        var students = await LoadTeachingTaskRosterAsync(id, cancellationToken);
        return Ok(new
        {
            task.Id,
            task.TaskNumber,
            task.TaskName,
            task.CourseCode,
            task.CourseName,
            task.Capacity,
            StudentCount = students.Count,
            Students = students
        });
    }

    private static string[] RosterExportHeaders => TabularExport.LocalizeHeaders(
        "StudentNumber", "Name", "Class", "Major", "Phone", "Email", "WeChat", "EmergencyContact",
        "EmergencyRelationship", "EmergencyPhone", "SpecialFlag", "SpecialNotes", "EntryMethod", "SelectedAt", "Term",
        "CourseCode", "CourseName", "TeachingClassCode", "TeachingClassName", "College", "EnrollmentYear", "Gender");
    [HttpGet("teaching-tasks/roster/export-columns")]
    [Authorize(Roles = SystemRoles.Teacher + "," + SystemRoles.SuperAdmin)]
    public IActionResult RosterExportColumns() => Ok(RosterExportHeaders);

    [HttpGet("teaching-tasks/{id:guid}/roster/export.xlsx")]
    [Authorize(Roles = SystemRoles.Teacher + "," + SystemRoles.SuperAdmin)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportTeachingTaskRoster(
        Guid id,
        CancellationToken cancellationToken, string? columns = null, string? format = null)
    {
        var task = await GetAssignedTeachingTaskAsync(id, cancellationToken);
        if (task is null) return NotFound();

        var students = await LoadTeachingTaskRosterAsync(id, cancellationToken);
        var rows = students.Select(student => new List<object?>
            {
                student.StudentNumber,
                student.Name,
                student.ClassName,
                student.MajorName,
                student.Phone,
                student.Email,
                student.WeChat,
                student.EmergencyContactName,
                student.EmergencyContactRelationship,
                student.EmergencyContactPhone,
                student.SpecialTags,
                student.SpecialNeeds,
                student.EnrolledAt.HasValue ? "选课" : "行政班关联",
                student.EnrolledAt?.ToString("yyyy-MM-dd HH:mm") ?? "-",
                task.TermName, task.CourseCode, task.CourseName, task.TaskNumber, task.TaskName,
                student.CollegeName, student.EnrollmentYear, student.Gender switch { Gender.Male => SharedResourceText.Get("Exports.Values.Male"), Gender.Female => SharedResourceText.Get("Exports.Values.Female"), _ => SharedResourceText.Get("Exports.Values.Unknown") }
            }).ToList<IReadOnlyList<object?>>();
        if (columns is not null || format is not null)
            return TabularExport.Create(this, SharedResourceText.Get("Exports.FileNames.ClassRoster"), RosterExportHeaders, rows, columns, format);
        var bytes = ExcelWorkbookHelper.Create(
            SharedResourceText.Get("Exports.FileNames.ClassRoster"),
            RosterExportHeaders,
            rows);
        return File(
            bytes,
            ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.ClassRoster"), ".xlsx", task.TaskNumber));
    }

    [HttpGet("teaching-tasks/{id:guid}/roster/moodle.csv")]
    [Authorize(Roles = SystemRoles.Teacher + "," + SystemRoles.SuperAdmin)]
    public async Task<ActionResult> ExportMoodleRoster(Guid id, [FromQuery] string courseShortName,
        [FromQuery] string? groupName, [FromQuery] bool includeTeachers, [FromQuery] string? teacherRole, CancellationToken cancellationToken)
    {
        var task = await GetAssignedTeachingTaskAsync(id, cancellationToken);
        if (task is null) return NotFound();
        courseShortName = courseShortName?.Trim() ?? "";
        groupName = groupName?.Trim();
        teacherRole = teacherRole?.Trim();
        if (courseShortName.Length == 0 || courseShortName.Length > 255 || groupName?.Length > 255 ||
            (!string.IsNullOrEmpty(groupName) && long.TryParse(groupName, out _)) ||
            (includeTeachers && (string.IsNullOrEmpty(teacherRole) || teacherRole.Length > 100 || long.TryParse(teacherRole, out _))))
            return BadRequest(new ProblemDetails { Detail = SharedResourceText.Get("CourseSelections.Messages.InvalidMoodleExportOptions"), Status = 400 });

        var students = await LoadTeachingTaskRosterAsync(id, cancellationToken);
        var entries = students.Select(x => (Username: x.StudentNumber.Trim().ToLowerInvariant(), Role: "student")).ToList();
        if (includeTeachers)
        {
            var teachers = await db.TeachingTasks.AsNoTracking().Where(x => x.Id == id)
                .SelectMany(x => x.Teachers.Select(t => t.Teacher!.TeacherNumber)).ToListAsync(cancellationToken);
            entries.AddRange(teachers.Select(x => (x.Trim().ToLowerInvariant(), teacherRole!)));
        }
        if (entries.Any(x => string.IsNullOrWhiteSpace(x.Username)) || entries.Select(x => x.Username).Distinct(StringComparer.Ordinal).Count() != entries.Count)
            return BadRequest(new ProblemDetails { Detail = SharedResourceText.Get("CourseSelections.Messages.InvalidMoodleUserCodes"), Status = 400 });

        static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        var csv = new StringBuilder("username,course1,role1,group1\r\n");
        foreach (var entry in entries)
            csv.AppendJoin(',', Csv(entry.Username), Csv(courseShortName), Csv(entry.Role), Csv(groupName ?? "")).Append("\r\n");
        var content = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        return File(content, "text/csv; charset=utf-8", DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.MoodleRoster"), ".csv", task.TaskNumber));
    }

    [HttpGet("courses/{courseId:guid}/roster/moodle.csv")]
    [Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.CollegeAdmin)]
    public async Task<ActionResult> ExportCourseMoodleRoster(Guid courseId, Guid academicTermId, string courseShortName,
        bool includeTeachers, string? teacherRole, CancellationToken cancellationToken)
    {
        var course = await db.Courses.AsNoTracking().FirstOrDefaultAsync(x => x.Id == courseId, cancellationToken);
        if (course is null) return NotFound();
        if (!TeachingTaskMaintenancePolicy.CanManage(currentUserDataScope.Current, course.CollegeId, course.Nature)) return Forbid();
        courseShortName = courseShortName?.Trim() ?? "";
        teacherRole = teacherRole?.Trim();
        if (academicTermId == Guid.Empty || courseShortName.Length == 0 || courseShortName.Length > 255 ||
            (includeTeachers && (string.IsNullOrEmpty(teacherRole) || teacherRole.Length > 100 || long.TryParse(teacherRole, out _))))
            return BadRequest(new ProblemDetails { Detail = SharedResourceText.Get("CourseSelections.Messages.MoodleCourseAndRoleRequired"), Status = 400 });
        var tasks = await db.TeachingTasks.AsNoTracking()
            .Where(x => x.CourseId == courseId && x.AcademicTermId == academicTermId && x.Status == TeachingTaskStatus.Published)
            .OrderBy(x => x.TaskNumber).Select(x => new { x.Id, x.TaskNumber }).ToListAsync(cancellationToken);
        if (tasks.Count == 0) return BadRequest(new ProblemDetails { Detail = SharedResourceText.Get("CourseSelections.Messages.NoPublishedClasses"), Status = 400 });

        var entries = new Dictionary<string, (Guid PersonId, string Role, HashSet<string> Groups)>(StringComparer.Ordinal);
        bool AddPerson(string number, Guid personId, string role, string group)
        {
            var username = number.Trim().ToLowerInvariant();
            if (username.Length == 0) return false;
            if (entries.TryGetValue(username, out var existing))
            {
                if (existing.PersonId != personId || existing.Role != role) return false;
                existing.Groups.Add(group);
            }
            else entries.Add(username, (personId, role, new HashSet<string>(StringComparer.Ordinal) { group }));
            return true;
        }
        var taskIds = tasks.Select(task => task.Id).ToArray();
        var rosterByTask = (await TeachingTaskRosterQuery.LoadForTasksAsync(db, taskIds, cancellationToken))
            .ToLookup(student => student.TeachingTaskId);
        var teachersByTask = includeTeachers
            ? (await db.TeachingTaskTeachers.AsNoTracking()
                .WhereIn(taskIds, teacher => teacher.TeachingTaskId)
                .Select(teacher => new { teacher.TeachingTaskId, teacher.Teacher!.Id, teacher.Teacher.TeacherNumber })
                .ToListAsync(cancellationToken)).ToLookup(teacher => teacher.TeachingTaskId)
            : null;
        foreach (var task in tasks)
        {
            var group = "教学班 " + task.TaskNumber;
            foreach (var student in rosterByTask[task.Id])
                if (!AddPerson(student.StudentNumber, student.StudentId, "student", group))
                    return BadRequest(new ProblemDetails { Detail = SharedResourceText.Get("CourseSelections.Messages.MoodleUsernameConflict"), Status = 400 });
            if (includeTeachers)
            {
                foreach (var teacher in teachersByTask![task.Id])
                    if (!AddPerson(teacher.TeacherNumber, teacher.Id, teacherRole!, group))
                        return BadRequest(new ProblemDetails { Detail = SharedResourceText.Get("CourseSelections.Messages.MoodleUsernameConflict"), Status = 400 });
            }
        }
        if (entries.Count == 0) return BadRequest(new ProblemDetails { Detail = SharedResourceText.Get("CourseSelections.Messages.EmptyRoster"), Status = 400 });
        static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        var count = entries.Values.Max(x => x.Groups.Count);
        var csv = new StringBuilder("username");
        for (var i = 1; i <= count; i++) csv.Append($",course{i},role{i},group{i}");
        csv.Append("\r\n");
        foreach (var (username, entry) in entries.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            csv.Append(Csv(username));
            var groups = entry.Groups.OrderBy(x => x, StringComparer.Ordinal).ToArray();
            for (var i = 0; i < count; i++)
                if (i < groups.Length) csv.Append(',').Append(Csv(courseShortName)).Append(',').Append(Csv(entry.Role)).Append(',').Append(Csv(groups[i]));
                else csv.Append(",,,");
            csv.Append("\r\n");
        }
        var content = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        return File(content, "text/csv; charset=utf-8", DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.MoodleCourseRoster"), ".csv", course.Code));
    }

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

    private Task<TeacherTeachingTaskInfo?> GetAssignedTeachingTaskAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        var isSuperAdmin = currentUserDataScope.Current.IsInRole(SystemRoles.SuperAdmin);
        return db.TeachingTasks.AsNoTracking()
            .Where(x =>
                x.Id == id &&
                (x.Status == TeachingTaskStatus.Published ||
                 x.Status == TeachingTaskStatus.Closed) &&
                (isSuperAdmin || x.Teachers.Any(item => item.Teacher!.UserId == userId)))
            .Select(x => new TeacherTeachingTaskInfo(
                x.Id,
                x.TaskNumber,
                x.Name,
                x.Course!.Code,
                x.Course.Name,
                x.Capacity,
                x.AcademicTerm!.Name))
            .FirstOrDefaultAsync(cancellationToken);
    }

    private Task<List<TeachingTaskRosterStudent>> LoadTeachingTaskRosterAsync(
        Guid teachingTaskId,
        CancellationToken cancellationToken) =>
        TeachingTaskRosterQuery.ForTask(db, teachingTaskId)
            .AsNoTracking()
            .OrderBy(x => x.StudentNumber)
            .Select(x => new TeachingTaskRosterStudent(
                x.Id,
                x.StudentNumber,
                x.Name,
                x.AdministrativeClass!.Name,
                x.AdministrativeClass.Major!.Name,
                x.Phone,
                x.Email,
                x.WeChat,
                x.EmergencyContactName,
                x.EmergencyContactRelationship,
                x.EmergencyContactPhone,
                x.SpecialTags,
                x.SpecialNeeds,
                db.CourseEnrollments
                    .Where(enrollment =>
                        enrollment.StudentId == x.Id &&
                        enrollment.Status == CourseEnrollmentStatus.Enrolled &&
                        enrollment.CourseSelectionOffering!.TeachingTaskId ==
                        teachingTaskId)
                    .OrderByDescending(enrollment => enrollment.EnrolledAt)
                    .Select(enrollment => (DateTime?)enrollment.EnrolledAt)
                    .FirstOrDefault(),
                x.AdministrativeClass.Major!.College!.Name,
                x.EnrollmentYear,
                x.Gender))
            .ToListAsync(cancellationToken);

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

    private sealed record TeacherTeachingTaskInfo(
        Guid Id,
        string TaskNumber,
        string TaskName,
        string CourseCode,
        string CourseName,
        int Capacity,
        string TermName);

    private sealed record TeachingTaskRosterStudent(
        Guid StudentId,
        string StudentNumber,
        string Name,
        string ClassName,
        string MajorName,
        string? Phone,
        string? Email,
        string? WeChat,
        string? EmergencyContactName,
        string? EmergencyContactRelationship,
        string? EmergencyContactPhone,
        string? SpecialTags,
        string? SpecialNeeds,
        DateTime? EnrolledAt,
        string CollegeName,
        int EnrollmentYear,
        Gender Gender);
}
