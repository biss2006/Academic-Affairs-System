using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Modules.Approvals.Application;
using Jiaowu.Api.Modules.Approvals.Application.Commands;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/teacher-course-applications")]
public sealed class TeacherCourseApplicationsController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope) : ControllerBase
{
    private const string ReviewRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin;

    [HttpGet("course-options")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<ActionResult> GetCourseOptions(CancellationToken cancellationToken)
    {
        return Ok(await db.Courses.AsNoTracking()
            .Where(x => x.IsEnabled && !x.IsArchived)
            .OrderBy(x => x.SortOrder)
            .ThenBy(x => x.Code)
            .Select(x => new
            {
                x.Id,
                x.Code,
                x.Name,
                x.CollegeId,
                CollegeName = x.College!.Name,
                x.Credits,
                x.Nature
            })
            .ToListAsync(cancellationToken));
    }

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<ActionResult> GetMine(
        Guid? academicTermId,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Page.Range"));

        var teacherId = await Access.CurrentTeacherIdAsync(cancellationToken);
        if (!teacherId.HasValue) return ConflictProblem(SharedResourceText.Get("TeacherCourseApplications.Messages.ActiveTeacherNotLinked"));
        var source = db.TeacherCourseApplications.AsNoTracking()
            .Where(x => x.TeacherId == teacherId.Value);
        if (academicTermId.HasValue)
            source = source.Where(x => x.AcademicTermId == academicTermId);
        var total = await source.CountAsync(cancellationToken);
        var items = await source
            .OrderByDescending(x => x.AcademicTerm!.StartDate)
            .ThenBy(x => x.Course!.Code)
            .ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                x.CourseId,
                CourseCode = x.Course!.Code,
                CourseName = x.Course.Name,
                CollegeName = x.Course.College!.Name,
                x.Status,
                x.Statement,
                x.ReviewComment,
                x.SubmittedAt,
                x.ReviewedAt
            })
            .ToListAsync(cancellationToken);
        return Ok(new PagedResult<object>(items, total, page, pageSize));
    }

    [HttpPost("mine")]
    [Authorize(Roles = SystemRoles.Teacher)]
    [ApprovalWindow("TeacherCourseApplication")]
    public async Task<ActionResult> Submit(
        TeacherCourseApplicationRequest request,
        CancellationToken cancellationToken) =>
        CommandResponse(await Commands.SubmitAsync(request.AcademicTermId, request.CourseId, request.Statement, cancellationToken));

    [HttpDelete("mine/{id:guid}")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<ActionResult> Withdraw(Guid id, CancellationToken cancellationToken) =>
        CommandResponse(await Commands.WithdrawAsync(id, cancellationToken));

    [HttpGet("reviews")]
    [Authorize(Roles = ReviewRoles)]
    public async Task<ActionResult> GetReviews(
        Guid? academicTermId,
        TeacherCourseApplicationStatus? status,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
            return ValidationProblem(SharedResourceText.Get("StudentStatusChanges.Page.Range"));

        var source = Access.Applications.AsNoTracking();
        if (academicTermId.HasValue)
            source = source.Where(x => x.AcademicTermId == academicTermId);
        if (status.HasValue) source = source.Where(x => x.Status == status);
        var total = await source.CountAsync(cancellationToken);
        var items = await source
            .OrderBy(x => x.Status)
            .ThenByDescending(x => x.SubmittedAt)
            .ThenBy(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.AcademicTermId,
                TermName = x.AcademicTerm!.Name,
                x.TeacherId,
                x.Teacher!.TeacherNumber,
                TeacherName = x.Teacher.Name,
                TeacherCollegeName = x.Teacher.College!.Name,
                x.CourseId,
                CourseCode = x.Course!.Code,
                CourseName = x.Course.Name,
                CourseCollegeName = x.Course.College!.Name,
                x.Status,
                x.Statement,
                x.ReviewComment,
                x.SubmittedAt,
                x.ReviewedAt
            })
            .ToListAsync(cancellationToken);
        return Ok(new PagedResult<object>(items, total, page, pageSize));
    }

    [HttpGet("assignment-options")]
    [Authorize(Roles = ReviewRoles)]
    public async Task<ActionResult> GetAssignmentOptions(
        CancellationToken cancellationToken)
    {
        var teachers = db.Teachers.AsNoTracking()
            .Where(x => x.Status == TeacherStatus.Active && !x.IsArchived);
        var collegeId = currentUserDataScope.Current.RestrictedCollegeId;
        if (collegeId.HasValue)
            teachers = teachers.Where(x => x.CollegeId == collegeId.Value);

        return Ok(new
        {
            Teachers = await teachers
                .OrderBy(x => x.TeacherNumber)
                .Select(x => new
                {
                    x.Id,
                    x.TeacherNumber,
                    x.Name,
                    x.Title,
                    x.CollegeId,
                    CollegeName = x.College!.Name
                })
                .ToListAsync(cancellationToken),
            Courses = await db.Courses.AsNoTracking()
                .Where(x => x.IsEnabled && !x.IsArchived)
                .OrderBy(x => x.SortOrder)
                .ThenBy(x => x.Code)
                .Select(x => new
                {
                    x.Id,
                    x.Code,
                    x.Name,
                    x.CollegeId,
                    CollegeName = x.College!.Name,
                    x.Credits,
                    x.Nature
                })
                .ToListAsync(cancellationToken)
        });
    }

    [HttpPost("assign")]
    [Authorize(Roles = ReviewRoles)]
    public async Task<ActionResult> Assign(
        TeacherCourseAssignmentRequest request,
        CancellationToken cancellationToken) =>
        CommandResponse(await Commands.AssignAsync(request.AcademicTermId, request.TeacherId, request.CourseId, request.Comment, cancellationToken));

    [HttpPost("{id:guid}/review")]
    [Authorize(Roles = ReviewRoles)]
    public async Task<ActionResult> Review(
        Guid id,
        TeacherCourseReviewRequest request,
        CancellationToken cancellationToken) =>
        CommandResponse(await Commands.ReviewAsync(id, request.Status, request.ReviewComment, cancellationToken));

    [HttpGet("eligible")]
    [Authorize(Roles = ReviewRoles)]
    public async Task<ActionResult> GetEligible(
        Guid academicTermId,
        Guid courseId,
        CancellationToken cancellationToken)
    {
        var source = Access.Applications.AsNoTracking()
            .Where(x =>
                x.AcademicTermId == academicTermId &&
                x.CourseId == courseId &&
                x.Status == TeacherCourseApplicationStatus.Approved &&
                x.Teacher!.Status == TeacherStatus.Active && !x.Teacher.IsArchived);
        return Ok(await source
            .OrderBy(x => x.Teacher!.TeacherNumber)
            .Select(x => new
            {
                x.TeacherId,
                x.Teacher!.TeacherNumber,
                x.Teacher.Name,
                x.Teacher.Title,
                CollegeName = x.Teacher.College!.Name
            })
            .ToListAsync(cancellationToken));
    }

    private TeacherCourseAccess Access => new(db, currentUserDataScope.Current);
    private TeacherCourseCommand Commands => new(db, currentUserDataScope.Current);

    private ActionResult CommandResponse(ApprovalCommandResult result) => result.Status switch
    {
        ApprovalCommandStatus.Created => Created(string.Empty, new { result.Id }),
        ApprovalCommandStatus.Assigned => Ok(new { result.Id }),
        ApprovalCommandStatus.Updated => NoContent(),
        ApprovalCommandStatus.Missing => NotFound(),
        ApprovalCommandStatus.Invalid => ValidationProblem(detail: result.Detail),
        ApprovalCommandStatus.Conflict when result.Detail is not null => ConflictProblem(result.Detail),
        _ => throw new InvalidOperationException($"Unexpected teacher course result: {result.Status}")
    };

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get(null, "Errors.OperationFailed.Title"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });
}

public sealed record TeacherCourseApplicationRequest(
    Guid AcademicTermId,
    Guid CourseId,
    [MaxLength(500)] string? Statement);

public sealed record TeacherCourseReviewRequest(
    TeacherCourseApplicationStatus Status,
    [MaxLength(500)] string? ReviewComment);

public sealed record TeacherCourseAssignmentRequest(
    Guid AcademicTermId,
    Guid TeacherId,
    Guid CourseId,
    [MaxLength(500)] string? Comment);
