using Jiaowu.Api.Modules.CourseSelection.Application.Queries;
using Jiaowu.Api.Modules.CourseSelection.Application;
using Jiaowu.Api.Modules.CourseSelection.Application.Commands;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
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
        CancellationToken cancellationToken)
    {
        var source = ApplyEnrollmentFilters(ScopedEnrollments(), query);
        var total = await source.CountAsync(cancellationToken);
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        var items = await ProjectEnrollments(OrderEnrollments(source))
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return Ok(new PagedResult<object>(items.Cast<object>().ToList(), total, page, pageSize));
    }

    private static string[] EnrollmentExportHeaders => TabularExport.LocalizeHeaders(
        "Term", "OfferingDepartment", "CourseCode", "CourseName", "TeachingClass", "StudentNumber", "Name", "Major",
        "AdministrativeClass", "Cohort", "EnrollmentStatus", "EnrollmentType", "EnrolledAt", "WithdrawnAt",
        "ExemptionApproval");
    private static string[] StudentEnrollmentExportHeaders => TabularExport.LocalizeHeaders(
        "StudentNumber", "Name", "Major", "AdministrativeClass", "Cohort", "EnrolledCourses", "InProgressCredits");

    [HttpGet("enrollments/export-columns")]
    [Authorize(Roles = OfferingManagers)]
    public IActionResult EnrollmentExportColumns(bool student = false) => Ok(student ? StudentEnrollmentExportHeaders : EnrollmentExportHeaders);

    [HttpGet("enrollments/export.xlsx")]
    [Authorize(Roles = OfferingManagers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportEnrollments(
        [FromQuery] CourseEnrollmentQuery query,
        CancellationToken cancellationToken, string? columns = null, string? format = null)
    {
        var items = await ProjectEnrollments(OrderEnrollments(
                ApplyEnrollmentFilters(ScopedEnrollments(), query)))
            .ToListAsync(cancellationToken);
        var rows = items.Select(x => (IReadOnlyList<object?>)[
            x.TermName, x.CollegeName, x.CourseCode, x.CourseName, x.TaskNumber,
            x.StudentNumber, x.StudentName, x.MajorName, x.ClassName, x.Grade,
            x.Status.ToString(), x.EnrollmentType.ToString(), x.EnrolledAt,
            x.WithdrawnAt, x.ExemptionStatus?.ToString() ?? "—"
        ]).ToList();
        return TabularExport.Create(this, SharedResourceText.Get("Exports.Sheets.StudentCourseEnrollments"), EnrollmentExportHeaders, rows, columns, format);
    }

    [HttpGet("enrollments/students")]
    [Authorize(Roles = OfferingManagers)]
    public async Task<ActionResult> GetStudentEnrollmentSummaries(
        [FromQuery] CourseEnrollmentQuery query,
        CancellationToken cancellationToken)
    {
        var source = ApplyEnrollmentFilters(ScopedEnrollments(), query);
        var matchingStudentIds = source.Select(x => x.StudentId).Distinct();
        var total = await matchingStudentIds.CountAsync(cancellationToken);
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);
        var pageStudentQuery = db.Students.AsNoTracking()
            .Where(x => matchingStudentIds.Contains(x.Id))
            .OrderBy(x => x.StudentNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize);
        var pageStudents = await pageStudentQuery
            .Select(x => new EnrollmentStudentIdentity(
                x.Id, x.StudentNumber, x.Name, x.AdministrativeClass!.Major!.Name,
                x.AdministrativeClass.Name, x.AdministrativeClass.Grade))
            .ToListAsync(cancellationToken);
        if (pageStudents.Count == 0)
        {
            return Ok(new PagedResult<StudentEnrollmentSummary>([], total, page, pageSize));
        }

        // MySql.EntityFrameworkCore 10 cannot type-map a parameterized Guid collection.
        // Keep the paged IDs as a server-side subquery instead of materializing Guid[].
        var pageStudentIds = pageStudentQuery.Select(x => x.Id);
        var enrollments = await ProjectEnrollments(OrderEnrollments(source.Where(x =>
                pageStudentIds.Contains(x.StudentId))))
            .ToListAsync(cancellationToken);
        var enrollmentsByStudent = enrollments.ToLookup(x => x.StudentId);
        var summaries = pageStudents.Select(student =>
        {
            var courses = enrollmentsByStudent[student.StudentId].ToList();
            return new StudentEnrollmentSummary(
                student.StudentId, student.StudentNumber, student.StudentName,
                student.MajorName, student.ClassName, student.Grade, courses,
                courses.Count, courses.Where(x => x.Status == CourseEnrollmentStatus.Enrolled)
                    .Sum(x => x.Credits));
        }).ToList();
        return Ok(new PagedResult<StudentEnrollmentSummary>(summaries, total, page, pageSize));
    }

    [HttpGet("enrollments/students/export.xlsx")]
    [Authorize(Roles = OfferingManagers)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, ExcelWorkbookHelper.ContentType)]
    public async Task<ActionResult> ExportStudentEnrollmentSummaries(
        [FromQuery] CourseEnrollmentQuery query,
        CancellationToken cancellationToken, string? columns = null, string? format = null)
    {
        var items = await ProjectEnrollments(OrderEnrollments(
                ApplyEnrollmentFilters(ScopedEnrollments(), query)))
            .ToListAsync(cancellationToken);
        var rows = items.GroupBy(x => new
        {
            x.StudentId,
            x.StudentNumber,
            x.StudentName,
            x.MajorName,
            x.ClassName,
            x.Grade
        })
            .OrderBy(x => x.Key.StudentNumber)
            .Select(group => (IReadOnlyList<object?>)[
                group.Key.StudentNumber, group.Key.StudentName, group.Key.MajorName,
                group.Key.ClassName, group.Key.Grade,
                string.Join("；", group.Select(x =>
                    $"{x.TermName} {x.CourseCode} {x.CourseName}（{x.Status}）")),
                group.Where(x => x.Status == CourseEnrollmentStatus.Enrolled)
                    .Sum(x => x.Credits)
            ]).ToList();
        return TabularExport.Create(this, SharedResourceText.Get("Exports.Sheets.StudentEnrollmentSummary"), StudentEnrollmentExportHeaders, rows, columns, format);
    }

    [HttpGet("rounds")]
    [Authorize(Roles = SelectionUsers)]
    public async Task<ActionResult> GetRounds(
        Guid? academicTermId,
        CancellationToken cancellationToken)
    {
        var source = db.CourseSelectionRounds.AsNoTracking().AsQueryable();
        if (academicTermId.HasValue)
            source = source.Where(x => x.AcademicTermId == academicTermId);
        if (currentUserDataScope.Current.IsInRole(SystemRoles.Student))
        {
            var userId = currentUserDataScope.Current.UserId;
            var studentGrade = await db.Students.AsNoTracking()
                .Where(x => x.UserId == userId)
                .Select(x => (int?)x.AdministrativeClass!.Grade)
                .FirstOrDefaultAsync(cancellationToken);
            source = source.Where(x => x.Status != CourseSelectionRoundStatus.Draft);
            if (studentGrade.HasValue)
            {
                source = source.Where(x =>
                    !x.EligibleGrades.Any() ||
                    x.EligibleGrades.Any(item => item.Grade == studentGrade.Value));
            }
            else
            {
                source = source.Where(_ => false);
            }
        }

        var now = DateTime.UtcNow;
        return Ok(await source
            .OrderByDescending(x => x.AcademicTerm!.StartDate)
            .ThenByDescending(x => x.StartsAt)
            .Select(x => new
            {
                x.Id,
                x.Name,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                TermIsCurrent = x.AcademicTerm.IsCurrent,
                TermIsArchived = x.AcademicTerm.IsArchived,
                x.StartsAt,
                x.EndsAt,
                x.WithdrawalEndsAt,
                x.MaxCredits,
                x.MaxCourseCount,
                x.Scope,
                EligibleGrades = x.EligibleGrades
                    .OrderBy(item => item.Grade)
                    .Select(item => item.Grade),
                x.Status,
                IsAvailableNow =
                    x.Status == CourseSelectionRoundStatus.Open &&
                    now >= x.StartsAt &&
                    now <= x.EndsAt,
                OfferingCount = x.Offerings.Count,
                x.Notes,
                x.UpdatedAt
            })
            .ToListAsync(cancellationToken));
    }

    [HttpGet("configuration-options")]
    [Authorize(Roles = RoundManagers)]
    public async Task<ActionResult> GetConfigurationOptions(
        CancellationToken cancellationToken)
    {
        var grades = await db.AdministrativeClasses.AsNoTracking()
            .Where(x => x.IsEnabled)
            .Select(x => x.Grade)
            .Distinct()
            .OrderByDescending(x => x)
            .ToListAsync(cancellationToken);
        return Ok(new { Grades = grades });
    }

    [HttpPost("rounds")]
    [Authorize(Roles = RoundManagers)]
    public async Task<ActionResult> CreateRound(
        CourseSelectionRoundRequest request,
        CancellationToken cancellationToken)
    {
        var validation = await ValidateRoundAsync(request, cancellationToken);
        if (validation is not null) return validation;
        var round = new CourseSelectionRound
        {
            AcademicTermId = request.AcademicTermId,
            Name = request.Name.Trim(),
            StartsAt = request.StartsAt.ToUniversalTime(),
            EndsAt = request.EndsAt.ToUniversalTime(),
            WithdrawalEndsAt = request.WithdrawalEndsAt.ToUniversalTime(),
            MaxCredits = request.MaxCredits,
            MaxCourseCount = request.MaxCourseCount,
            Scope = request.Scope,
            EligibleGrades = NormalizeGrades(request.EligibleGrades)
                .Select(grade => new CourseSelectionRoundGrade { Grade = grade })
                .ToList(),
            Notes = Normalize(request.Notes)
        };
        db.CourseSelectionRounds.Add(round);
        return await SaveAsync(round.Id, true, cancellationToken);
    }

    [HttpPut("rounds/{id:guid}")]
    [Authorize(Roles = RoundManagers)]
    public async Task<ActionResult> UpdateRound(
        Guid id,
        CourseSelectionRoundRequest request,
        CancellationToken cancellationToken)
    {
        var round = await db.CourseSelectionRounds
            .Include(x => x.EligibleGrades)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (round is null) return NotFound();
        if (round.Status != CourseSelectionRoundStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("CourseSelection.Errors.OnlyDraftEnrollmentRoundsCanBeEdited"));
        var validation = await ValidateRoundAsync(request, cancellationToken);
        if (validation is not null) return validation;
        round.AcademicTermId = request.AcademicTermId;
        round.Name = request.Name.Trim();
        round.StartsAt = request.StartsAt.ToUniversalTime();
        round.EndsAt = request.EndsAt.ToUniversalTime();
        round.WithdrawalEndsAt = request.WithdrawalEndsAt.ToUniversalTime();
        round.MaxCredits = request.MaxCredits;
        round.MaxCourseCount = request.MaxCourseCount;
        round.Scope = request.Scope;
        var requestedGrades = NormalizeGrades(request.EligibleGrades);
        var requestedGradeSet = requestedGrades.ToHashSet();
        db.CourseSelectionRoundGrades.RemoveRange(
            round.EligibleGrades.Where(x => !requestedGradeSet.Contains(x.Grade)));
        foreach (var grade in requestedGrades.Where(grade =>
                     round.EligibleGrades.All(x => x.Grade != grade)))
        {
            round.EligibleGrades.Add(new CourseSelectionRoundGrade
            {
                CourseSelectionRoundId = round.Id,
                Grade = grade
            });
        }
        round.Notes = Normalize(request.Notes);
        return await SaveAsync(id, false, cancellationToken);
    }

    [HttpDelete("rounds/{id:guid}")]
    [Authorize(Roles = RoundManagers)]
    public async Task<ActionResult> DeleteRound(Guid id, CancellationToken cancellationToken)
    {
        var round = await db.CourseSelectionRounds.FindAsync([id], cancellationToken);
        if (round is null) return NotFound();
        if (round.Status != CourseSelectionRoundStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("CourseSelection.Errors.OnlyDraftEnrollmentRoundsCanBeDeleted"));
        db.CourseSelectionRounds.Remove(round);
        return await SaveAsync(id, false, cancellationToken);
    }

    [HttpPost("rounds/{id:guid}/open")]
    [Authorize(Roles = RoundManagers)]
    public async Task<ActionResult> OpenRound(Guid id, CancellationToken cancellationToken)
    {
        var round = await db.CourseSelectionRounds
            .Include(x => x.Offerings)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (round is null) return NotFound();
        if (round.Status != CourseSelectionRoundStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("CourseSelection.Errors.OnlyDraftEnrollmentRoundsCanBeOpened"));
        if (round.Offerings.Count == 0)
            return ConflictProblem(SharedResourceText.Get("CourseSelection.Errors.AddAtLeastOneTeachingClassBeforeOpeningEnrollment"));
        round.Status = CourseSelectionRoundStatus.Open;
        return await SaveAsync(id, false, cancellationToken);
    }

    [HttpPost("rounds/{id:guid}/close")]
    [Authorize(Roles = RoundManagers)]
    public async Task<ActionResult> CloseRound(Guid id, CancellationToken cancellationToken) =>
        EnrollmentResponse(await new CloseRoundCommand(db).CloseRound(id, cancellationToken));

    [HttpGet("rounds/{roundId:guid}/offerings")]
    [Authorize(Roles = OfferingManagers)]
    public async Task<ActionResult> GetOfferings(
        Guid roundId,
        CancellationToken cancellationToken)
    {
        var source = enrollmentAccess.ScopedOfferings()
            .AsNoTracking()
            .AsSplitQuery()
            .Where(x => x.CourseSelectionRoundId == roundId);
        return Ok(await source
            .OrderBy(x => x.TeachingTask!.Course!.Code)
            .ThenBy(x => x.TeachingTask!.TaskNumber)
            .Select(x => new
            {
                x.Id,
                x.CourseSelectionRoundId,
                x.TeachingTaskId,
                x.TeachingTask!.TaskNumber,
                TaskName = x.TeachingTask.Name,
                CourseCode = x.TeachingTask.Course!.Code,
                CourseName = x.TeachingTask.Course.Name,
                CourseNature = x.TeachingTask.Course.Nature,
                CollegeName = x.TeachingTask.Course.College!.Name,
                x.TeachingTask.Course.Credits,
                TeacherNames = x.TeachingTask.Teachers
                    .OrderByDescending(item => item.IsPrimary)
                    .Select(item => item.Teacher!.Name),
                ClassNames = x.TeachingTask.Classes
                    .Select(item => item.AdministrativeClass!.Name),
                x.Capacity,
                EnrolledCount = x.Enrollments.Count(item =>
                    item.Status == CourseEnrollmentStatus.Enrolled),
                WaitlistedCount = x.Enrollments.Count(item =>
                    item.Status == CourseEnrollmentStatus.Waitlisted),
                x.IsOpenToAll,
                x.Notes,
                x.UpdatedAt
            })
            .ToListAsync(cancellationToken));
    }

    [HttpPost("rounds/{roundId:guid}/offerings")]
    [Authorize(Roles = OfferingManagers)]
    public async Task<ActionResult> CreateOffering(
        Guid roundId,
        CourseSelectionOfferingRequest request,
        CancellationToken cancellationToken)
    {
        var round = await db.CourseSelectionRounds.FindAsync([roundId], cancellationToken);
        if (round is null) return NotFound();
        if (round.Status != CourseSelectionRoundStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("CourseSelection.Errors.TeachingClassesCannotBeChangedAfterTheEnrollmentRoundOpens"));
        var task = await FindAccessibleTaskAsync(request.TeachingTaskId, cancellationToken);
        var validation = ValidateOffering(round, task, request);
        if (validation is not null) return validation;
        var offering = new CourseSelectionOffering
        {
            CourseSelectionRoundId = roundId,
            TeachingTaskId = request.TeachingTaskId,
            Capacity = request.Capacity,
            IsOpenToAll = request.IsOpenToAll,
            Notes = Normalize(request.Notes)
        };
        db.CourseSelectionOfferings.Add(offering);
        return await SaveAsync(offering.Id, true, cancellationToken);
    }

    [HttpPut("rounds/{roundId:guid}/offerings/{id:guid}")]
    [Authorize(Roles = OfferingManagers)]
    public async Task<ActionResult> UpdateOffering(
        Guid roundId,
        Guid id,
        CourseSelectionOfferingRequest request,
        CancellationToken cancellationToken)
    {
        var offering = await enrollmentAccess.ScopedOfferings()
            .Include(x => x.CourseSelectionRound)
            .FirstOrDefaultAsync(
                x => x.Id == id && x.CourseSelectionRoundId == roundId,
                cancellationToken);
        if (offering is null) return NotFound();
        if (offering.CourseSelectionRound!.Status != CourseSelectionRoundStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("CourseSelection.Errors.TeachingClassesCannotBeChangedAfterTheEnrollmentRoundOpens"));
        var task = await FindAccessibleTaskAsync(request.TeachingTaskId, cancellationToken);
        var validation = ValidateOffering(offering.CourseSelectionRound, task, request);
        if (validation is not null) return validation;
        offering.TeachingTaskId = request.TeachingTaskId;
        offering.Capacity = request.Capacity;
        offering.IsOpenToAll = request.IsOpenToAll;
        offering.Notes = Normalize(request.Notes);
        return await SaveAsync(id, false, cancellationToken);
    }

    [HttpDelete("rounds/{roundId:guid}/offerings/{id:guid}")]
    [Authorize(Roles = OfferingManagers)]
    public async Task<ActionResult> DeleteOffering(
        Guid roundId,
        Guid id,
        CancellationToken cancellationToken)
    {
        var offering = await enrollmentAccess.ScopedOfferings()
            .Include(x => x.CourseSelectionRound)
            .FirstOrDefaultAsync(
                x => x.Id == id && x.CourseSelectionRoundId == roundId,
                cancellationToken);
        if (offering is null) return NotFound();
        if (offering.CourseSelectionRound!.Status != CourseSelectionRoundStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("CourseSelection.Errors.TeachingClassesCannotBeChangedAfterTheEnrollmentRoundOpens"));
        db.CourseSelectionOfferings.Remove(offering);
        return await SaveAsync(id, false, cancellationToken);
    }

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
        CancellationToken cancellationToken = default)
    {
        studentPage = Math.Max(1, studentPage);
        studentPageSize = Math.Clamp(studentPageSize, 10, 100);
        waitlistPage = Math.Max(1, waitlistPage);
        waitlistPageSize = Math.Clamp(waitlistPageSize, 10, 100);
        var offering = await db.CourseSelectionOfferings.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.TeachingTaskId,
                x.TeachingTask!.TaskNumber,
                TaskName = x.TeachingTask.Name,
                CourseCode = x.TeachingTask.Course!.Code,
                CourseName = x.TeachingTask.Course!.Name,
                CourseNature = x.TeachingTask.Course.Nature,
                CollegeId = x.TeachingTask.Course.CollegeId,
                TeacherUserIds = x.TeachingTask.Teachers
                    .Select(item => item.Teacher!.UserId),
                x.CourseSelectionRoundId,
                RoundStatus = x.CourseSelectionRound!.Status,
                x.Capacity
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (offering is null) return NotFound();
        var scope = currentUserDataScope.Current;
        var isAssignedTeacher =
            scope.IsInRole(SystemRoles.Teacher) &&
            offering.TeacherUserIds.Contains(scope.UserId);
        if (!isAssignedTeacher && !scope.CanAccessCollege(offering.CollegeId))
            return Forbid();

        var enrolledSource = db.CourseEnrollments.AsNoTracking()
            .Where(x =>
                x.CourseSelectionOfferingId == id &&
                x.Status == CourseEnrollmentStatus.Enrolled);
        var waitlistSource = db.CourseEnrollments.AsNoTracking()
            .Where(x =>
                x.CourseSelectionOfferingId == id &&
                x.Status == CourseEnrollmentStatus.Waitlisted);
        var enrolledCount = await enrolledSource.CountAsync(cancellationToken);
        var waitlistedCount = await waitlistSource.CountAsync(cancellationToken);
        var rosterSource = db.CourseEnrollments.AsNoTracking().Where(x =>
            x.CourseSelectionOfferingId == id &&
            (x.Status == CourseEnrollmentStatus.Enrolled ||
             x.Status == CourseEnrollmentStatus.Waitlisted));
        var filterOptions = await rosterSource
            .Select(x => new
            {
                Grade = x.Student!.AdministrativeClass!.Grade,
                MajorId = x.Student.AdministrativeClass.MajorId,
                MajorName = x.Student.AdministrativeClass.Major!.Name,
                ClassId = x.Student.AdministrativeClassId,
                ClassName = x.Student.AdministrativeClass.Name
            })
            .Distinct()
            .ToListAsync(cancellationToken);
        if (grade.HasValue)
        {
            enrolledSource = enrolledSource.Where(x => x.Student!.AdministrativeClass!.Grade == grade.Value);
            waitlistSource = waitlistSource.Where(x => x.Student!.AdministrativeClass!.Grade == grade.Value);
        }
        if (majorId.HasValue)
        {
            enrolledSource = enrolledSource.Where(x => x.Student!.AdministrativeClass!.MajorId == majorId.Value);
            waitlistSource = waitlistSource.Where(x => x.Student!.AdministrativeClass!.MajorId == majorId.Value);
        }
        if (administrativeClassId.HasValue)
        {
            enrolledSource = enrolledSource.Where(x => x.Student!.AdministrativeClassId == administrativeClassId.Value);
            waitlistSource = waitlistSource.Where(x => x.Student!.AdministrativeClassId == administrativeClassId.Value);
        }
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            enrolledSource = enrolledSource.Where(x =>
                x.Student!.StudentNumber.Contains(keyword) ||
                x.Student.Name.Contains(keyword) ||
                x.Student.AdministrativeClass!.Name.Contains(keyword));
            waitlistSource = waitlistSource.Where(x =>
                x.Student!.StudentNumber.Contains(keyword) ||
                x.Student.Name.Contains(keyword) ||
                x.Student.AdministrativeClass!.Name.Contains(keyword));
        }
        var enrolledTotal = await enrolledSource.CountAsync(cancellationToken);
        var waitlistedTotal = await waitlistSource.CountAsync(cancellationToken);
        var students = await enrolledSource
            .OrderBy(x => x.Student!.StudentNumber)
            .Skip((studentPage - 1) * studentPageSize)
            .Take(studentPageSize)
            .Select(x => new
            {
                x.Id,
                x.StudentId,
                x.Student!.StudentNumber,
                x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name,
                MajorName = x.Student.AdministrativeClass.Major!.Name,
                Grade = x.Student.AdministrativeClass.Grade,
                x.EnrolledAt
            })
            .ToListAsync(cancellationToken);
        var waitlistedRows = await WaitlistOrder.Ordered(waitlistSource)
            .Skip((waitlistPage - 1) * waitlistPageSize)
            .Take(waitlistPageSize)
            .Select(x => new
            {
                x.Id,
                x.StudentId,
                x.Student!.StudentNumber,
                x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name,
                MajorName = x.Student.AdministrativeClass.Major!.Name,
                Grade = x.Student.AdministrativeClass.Grade,
                x.WaitlistedAt
            })
            .ToListAsync(cancellationToken);
        var waitlist = waitlistedRows
            .Select((item, index) => new
            {
                item.Id,
                item.StudentId,
                item.StudentNumber,
                item.Name,
                item.ClassName,
                item.MajorName,
                item.Grade,
                item.WaitlistedAt,
                Position = (waitlistPage - 1) * waitlistPageSize + index + 1
            })
            .ToList();
        return Ok(new
        {
            offering.Id,
            offering.TeachingTaskId,
            offering.TaskNumber,
            offering.TaskName,
            offering.CourseCode,
            offering.CourseName,
            offering.CourseNature,
            offering.Capacity,
            EnrolledCount = enrolledCount,
            Students = students,
            StudentPage = studentPage,
            StudentPageSize = studentPageSize,
            StudentTotal = enrolledTotal,
            WaitlistedCount = waitlistedCount,
            Waitlist = waitlist,
            WaitlistPage = waitlistPage,
            WaitlistPageSize = waitlistPageSize,
            WaitlistTotal = waitlistedTotal,
            FilterOptions = new
            {
                Grades = filterOptions.Select(x => x.Grade).Distinct().OrderBy(x => x),
                Majors = filterOptions.Select(x => new { x.MajorId, x.MajorName }).Distinct()
                    .OrderBy(x => x.MajorName),
                Classes = filterOptions.Select(x => new { x.ClassId, x.ClassName, x.MajorId })
                    .Distinct().OrderBy(x => x.ClassName)
            },
            CanManageWaitlist =
                offering.RoundStatus == CourseSelectionRoundStatus.Open &&
                (scope.IsInRole(SystemRoles.SuperAdmin) ||
                 scope.IsInRole(SystemRoles.AcademicAdmin) ||
                 scope.IsInRole(SystemRoles.CollegeAdmin)),
            CanProxyEnroll =
                CourseSelectionRules.SupportsProxyEnrollment(offering.CourseNature) &&
                offering.RoundStatus != CourseSelectionRoundStatus.Draft &&
                (currentUserDataScope.Current.IsInRole(SystemRoles.SuperAdmin) ||
                 currentUserDataScope.Current.IsInRole(SystemRoles.AcademicAdmin))
        });
    }

    [HttpGet("offerings/{id:guid}/eligible-students")]
    [Authorize(Roles = OfferingManagers)]
    public async Task<ActionResult> GetEligibleStudents(
        Guid id,
        string? keyword = null,
        int page = 1,
        int pageSize = 20,
        bool forceMode = false,
        CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 10, 100);
        var offering = await db.CourseSelectionOfferings.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.IsOpenToAll,
                CourseNature = x.TeachingTask!.Course!.Nature,
                CollegeId = x.TeachingTask.Course.CollegeId,
                RoundStatus = x.CourseSelectionRound!.Status,
                EligibleGrades = x.CourseSelectionRound.EligibleGrades
                    .Select(item => item.Grade),
                ClassIds = x.TeachingTask.Classes
                    .Select(item => item.AdministrativeClassId)
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (offering is null) return NotFound();
        if (!currentUserDataScope.Current.CanAccessCollege(offering.CollegeId))
            return Forbid();
        if (!forceMode && !CourseSelectionRules.SupportsProxyEnrollment(offering.CourseNature))
            return ConflictProblem(SharedResourceText.Get("CourseSelection.Errors.AdministrativeEnrollmentIsOnlyAvailableForRequiredGeneralCourses"));
        if (offering.RoundStatus == CourseSelectionRoundStatus.Draft)
            return ConflictProblem(SharedResourceText.Get("CourseSelection.Errors.ThisActionIsOnlyAvailableAfterEnrollmentOpens"));

        var source = db.Students.AsNoTracking()
            .Where(x =>
                x.Status == StudentStatus.Active &&
                !db.CourseEnrollments.Any(enrollment =>
                    enrollment.CourseSelectionOfferingId == id &&
                    enrollment.StudentId == x.Id &&
                    enrollment.Status == CourseEnrollmentStatus.Enrolled));
        if (!forceMode && offering.EligibleGrades.Any())
        {
            source = source.WhereIn(
                offering.EligibleGrades,
                x => x.AdministrativeClass!.Grade);
        }
        if (!forceMode && !offering.IsOpenToAll)
            source = source.WhereIn(offering.ClassIds, x => x.AdministrativeClassId);
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            keyword = keyword.Trim();
            source = source.Where(x =>
                x.StudentNumber.Contains(keyword) ||
                x.Name.Contains(keyword) ||
                x.AdministrativeClass!.Name.Contains(keyword));
        }

        var total = await source.CountAsync(cancellationToken);
        var items = await source
            .OrderBy(x => x.StudentNumber)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.StudentNumber,
                x.Name,
                ClassName = x.AdministrativeClass!.Name,
                Grade = x.AdministrativeClass.Grade,
                MajorName = x.AdministrativeClass.Major!.Name,
                CollegeName = x.AdministrativeClass.Major.College!.Name
            })
            .ToListAsync(cancellationToken);
        return Ok(new { Items = items, Total = total, Page = page, PageSize = pageSize });
    }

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
        var offering = await db.CourseSelectionOfferings.AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new
            {
                x.Id,
                x.TeachingTask!.TaskNumber,
                CourseCode = x.TeachingTask.Course!.Code,
                CourseName = x.TeachingTask.Course.Name,
                RoundName = x.CourseSelectionRound!.Name,
                CollegeId = x.TeachingTask.Course.CollegeId,
                TeacherUserIds = x.TeachingTask.Teachers
                    .Select(item => item.Teacher!.UserId)
            })
            .FirstOrDefaultAsync(cancellationToken);
        if (offering is null) return NotFound();

        var scope = currentUserDataScope.Current;
        var isAssignedTeacher =
            scope.IsInRole(SystemRoles.Teacher) &&
            offering.TeacherUserIds.Contains(scope.UserId);
        if (!isAssignedTeacher && !scope.CanAccessCollege(offering.CollegeId))
            return Forbid();

        var students = await db.CourseEnrollments.AsNoTracking()
            .Where(x =>
                x.CourseSelectionOfferingId == id &&
                x.Status == CourseEnrollmentStatus.Enrolled)
            .OrderBy(x => x.Student!.StudentNumber)
            .Select(x => new
            {
                x.Student!.StudentNumber,
                x.Student.Name,
                ClassName = x.Student.AdministrativeClass!.Name,
                MajorName = x.Student.AdministrativeClass.Major!.Name,
                x.EnrolledAt
            })
            .ToListAsync(cancellationToken);

        var bytes = ExcelWorkbookHelper.Create(
            "选课名单",
            ["学号", "姓名", "班级", "专业", "选课时间"],
            students.Select(s => new List<object?>
            {
                s.StudentNumber, s.Name, s.ClassName, s.MajorName,
                s.EnrolledAt.ToString("yyyy-MM-dd HH:mm")
            }).ToList<IReadOnlyList<object?>>());
        return File(bytes, ExcelWorkbookHelper.ContentType,
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.EnrollmentRoster"), ".xlsx", offering.TaskNumber));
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

    private async Task<TeachingTask?> FindAccessibleTaskAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        var scope = currentUserDataScope.Current;
        var source = db.TeachingTasks.AsNoTracking().AsQueryable();
        if (scope.Scope != DataScope.All)
        {
            source = source.Where(x =>
                x.Course!.CollegeId == scope.RestrictedCollegeId);
        }
        return await source
            .Include(x => x.Course)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    private ActionResult? ValidateOffering(
        CourseSelectionRound round,
        TeachingTask? task,
        CourseSelectionOfferingRequest request)
    {
        if (task is null) return ValidationProblem(SharedResourceText.Get("CourseSelection.Errors.TheSelectedTeachingClassDoesNotExistOrIsOutsideYourDataScope"));
        if (task.AcademicTermId != round.AcademicTermId)
            return ValidationProblem(SharedResourceText.Get("CourseSelection.Errors.TheTeachingClassAndEnrollmentRoundMustBelongToTheSameTerm"));
        if (task.Status != TeachingTaskStatus.Published)
            return ValidationProblem(SharedResourceText.Get("CourseSelection.Errors.OnlyPublishedTeachingClassesCanBeOfferedForEnrollment"));
        if (request.Capacity > task.Capacity)
            return ValidationProblem(SharedResourceText.Get("CourseSelection.Messages.CapacityAboveClassLimit", task.Capacity));
        return null;
    }

    private async Task<ActionResult?> ValidateRoundAsync(
        CourseSelectionRoundRequest request,
        CancellationToken cancellationToken)
    {
        var startsAt = request.StartsAt.ToUniversalTime();
        var endsAt = request.EndsAt.ToUniversalTime();
        var withdrawalEndsAt = request.WithdrawalEndsAt.ToUniversalTime();
        if (startsAt >= endsAt)
            return ValidationProblem(SharedResourceText.Get("CourseSelection.Errors.EnrollmentMustStartBeforeItEnds"));
        if (withdrawalEndsAt < endsAt)
            return ValidationProblem(SharedResourceText.Get("CourseSelection.Errors.TheWithdrawalDeadlineCannotBeEarlierThanTheEnrollmentEndTime"));
        if (!Enum.IsDefined(request.Scope))
            return ValidationProblem(SharedResourceText.Get("CourseSelection.Errors.TheEnrollmentRoundTypeIsInvalid"));
        var eligibleGrades = NormalizeGrades(request.EligibleGrades);
        if (eligibleGrades.Length > 20)
            return ValidationProblem(SharedResourceText.Get("CourseSelection.Errors.AnEnrollmentRoundCanSpecifyAtMost20EligibleYears"));
        if (eligibleGrades.Any(grade => grade is < 2000 or > 2200))
            return ValidationProblem(SharedResourceText.Get("CourseSelection.Errors.EligibleYearsMustBeBetween2000And2200"));
        if (!await db.AcademicTerms.AnyAsync(
                x => x.Id == request.AcademicTermId && x.IsEnabled,
                cancellationToken))
            return ValidationProblem(SharedResourceText.Get("CourseSelection.Errors.TheSelectedTermDoesNotExistOrIsDisabled"));
        return null;
    }

    private async Task<ActionResult> SaveAsync(
        Guid id,
        bool created,
        CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return created ? Created(string.Empty, new { id }) : NoContent();
        }
        catch (DbUpdateException)
        {
            return ConflictProblem(SharedResourceText.Get("CourseSelection.Errors.TheRecordIsDuplicatedCapacityHasChangedOrRelatedDataIsNoLongerValid"));
        }
    }

    private IQueryable<CourseEnrollment> ScopedEnrollments()
    {
        var source = db.CourseEnrollments.AsNoTracking();
        var scope = currentUserDataScope.Current;
        return scope.Scope == DataScope.All
            ? source
            : source.Where(x =>
                x.CourseSelectionOffering!.TeachingTask!.Course!.CollegeId ==
                scope.RestrictedCollegeId);
    }

    private IQueryable<CourseEnrollment> ApplyEnrollmentFilters(
        IQueryable<CourseEnrollment> source,
        CourseEnrollmentQuery query)
    {
        if (query.AcademicTermId.HasValue)
            source = source.Where(x => x.CourseSelectionOffering!.CourseSelectionRound!
                .AcademicTermId == query.AcademicTermId.Value);
        if (query.CourseId.HasValue)
            source = source.Where(x => x.CourseSelectionOffering!.TeachingTask!.CourseId ==
                query.CourseId.Value);
        if (query.CollegeId.HasValue)
            source = source.Where(x => x.CourseSelectionOffering!.TeachingTask!.Course!.CollegeId ==
                query.CollegeId.Value);
        if (query.MajorId.HasValue)
            source = source.Where(x => x.Student!.AdministrativeClass!.MajorId ==
                query.MajorId.Value);
        if (query.AdministrativeClassId.HasValue)
            source = source.Where(x => x.Student!.AdministrativeClassId ==
                query.AdministrativeClassId.Value);
        if (query.Grade.HasValue)
            source = source.Where(x => x.Student!.AdministrativeClass!.Grade == query.Grade.Value);
        if (query.EnrollmentYear.HasValue)
            source = source.Where(x => x.Student!.EnrollmentYear == query.EnrollmentYear.Value);
        if (query.Status.HasValue)
            source = source.Where(x => x.Status == query.Status.Value);
        if (query.EnrollmentType.HasValue)
            source = source.Where(x => x.EnrollmentType == query.EnrollmentType.Value);
        if (query.ExemptionStatus.HasValue)
            source = source.Where(x => db.CourseExemptions
                .Where(exemption => exemption.StudentId == x.StudentId &&
                    exemption.TeachingTaskId == x.CourseSelectionOffering!.TeachingTaskId)
                .OrderByDescending(exemption => exemption.CreatedAt)
                .Select(exemption => (ApprovalStatus?)exemption.Status)
                .FirstOrDefault() == query.ExemptionStatus.Value);
        if (!string.IsNullOrWhiteSpace(query.Keyword))
        {
            var keyword = query.Keyword.Trim();
            source = source.Where(x =>
                x.Student!.StudentNumber.Contains(keyword) ||
                x.Student.Name.Contains(keyword) ||
                x.CourseSelectionOffering!.TeachingTask!.Course!.Code.Contains(keyword) ||
                x.CourseSelectionOffering.TeachingTask.Course.Name.Contains(keyword) ||
                x.CourseSelectionOffering.TeachingTask.TaskNumber.Contains(keyword));
        }
        return source;
    }

    private static IOrderedQueryable<CourseEnrollment> OrderEnrollments(
        IQueryable<CourseEnrollment> source) => source
        .OrderByDescending(x => x.CourseSelectionOffering!.CourseSelectionRound!
            .AcademicTerm!.StartDate)
        .ThenBy(x => x.CourseSelectionOffering!.TeachingTask!.Course!.Code)
        .ThenBy(x => x.Student!.StudentNumber);

    private IQueryable<CourseEnrollmentListItem> ProjectEnrollments(
        IQueryable<CourseEnrollment> source) => source.Select(x => new CourseEnrollmentListItem(
            x.Id,
            x.StudentId,
            x.CourseSelectionOfferingId,
            x.CourseSelectionOffering!.CourseSelectionRound!.AcademicTerm!.Name,
            x.CourseSelectionOffering.CourseSelectionRound.AcademicTerm.StartDate,
            x.CourseSelectionOffering.TeachingTask!.Course!.College!.Name,
            x.CourseSelectionOffering.TeachingTask.Course.Code,
            x.CourseSelectionOffering.TeachingTask.Course.Name,
            x.CourseSelectionOffering.TeachingTask.TaskNumber,
            x.CourseSelectionOffering.TeachingTask.Course.Credits,
            x.Student!.StudentNumber,
            x.Student.Name,
            x.Student.AdministrativeClass!.Major!.Name,
            x.Student.AdministrativeClass.Name,
            x.Student.AdministrativeClass.Grade,
            x.Status,
            x.EnrollmentType,
            x.EnrolledAt,
            x.WithdrawnAt,
            db.CourseExemptions
                .Where(exemption => exemption.StudentId == x.StudentId &&
                    exemption.TeachingTaskId == x.CourseSelectionOffering.TeachingTaskId)
                .OrderByDescending(exemption => exemption.CreatedAt)
                .Select(exemption => (ApprovalStatus?)exemption.Status)
                .FirstOrDefault()));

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

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static int[] NormalizeGrades(IEnumerable<int>? values) =>
        values?.Distinct().OrderBy(x => x).ToArray() ?? [];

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

public sealed record CourseSelectionRoundRequest(
    Guid AcademicTermId,
    [Required, MaxLength(120)] string Name,
    DateTime StartsAt,
    DateTime EndsAt,
    DateTime WithdrawalEndsAt,
    [Range(typeof(decimal), "0.5", "99")] decimal MaxCredits,
    [Range(1, 100)] int? MaxCourseCount,
    IReadOnlyCollection<int>? EligibleGrades,
    [MaxLength(500)] string? Notes,
    CourseSelectionScope Scope = CourseSelectionScope.All);

public sealed record CourseSelectionOfferingRequest(
    Guid TeachingTaskId,
    [Range(1, 10000)] int Capacity,
    bool IsOpenToAll,
    [MaxLength(500)] string? Notes);

public sealed record StudentEnrollmentRequest(Guid OfferingId);

public sealed record AdminEnrollmentRequest(
    [MinLength(1)] IReadOnlyCollection<Guid> StudentIds);

public sealed record ForceEnrollmentRequest(
    [MinLength(1)] IReadOnlyCollection<Guid> StudentIds);

public sealed record CourseEnrollmentQuery(
    Guid? AcademicTermId,
    Guid? CourseId,
    Guid? CollegeId,
    Guid? MajorId,
    Guid? AdministrativeClassId,
    int? Grade,
    int? EnrollmentYear,
    CourseEnrollmentStatus? Status,
    EnrollmentType? EnrollmentType,
    ApprovalStatus? ExemptionStatus,
    string? Keyword,
    int Page = 1,
    int PageSize = 20);

public sealed record CourseEnrollmentListItem(
    Guid Id,
    Guid StudentId,
    Guid CourseSelectionOfferingId,
    string TermName,
    DateOnly TermStartDate,
    string CollegeName,
    string CourseCode,
    string CourseName,
    string TaskNumber,
    decimal Credits,
    string StudentNumber,
    string StudentName,
    string MajorName,
    string ClassName,
    int Grade,
    CourseEnrollmentStatus Status,
    EnrollmentType EnrollmentType,
    DateTime? EnrolledAt,
    DateTime? WithdrawnAt,
    ApprovalStatus? ExemptionStatus);

public sealed record EnrollmentStudentIdentity(
    Guid StudentId,
    string StudentNumber,
    string StudentName,
    string MajorName,
    string ClassName,
    int Grade);

public sealed record StudentEnrollmentSummary(
    Guid StudentId,
    string StudentNumber,
    string StudentName,
    string MajorName,
    string ClassName,
    int Grade,
    IReadOnlyList<CourseEnrollmentListItem> Courses,
    int CourseCount,
    decimal ActiveCredits);
