using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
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

        var teacher = await CurrentTeacherAsync(cancellationToken);
        if (teacher is null) return ConflictProblem(SharedResourceText.Get("TeacherCourseApplications.Messages.ActiveTeacherNotLinked"));
        var source = db.TeacherCourseApplications.AsNoTracking()
            .Where(x => x.TeacherId == teacher.Id);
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
        CancellationToken cancellationToken)
    {
        var teacher = await CurrentTeacherAsync(cancellationToken);
        if (teacher is null) return ConflictProblem(SharedResourceText.Get("TeacherCourseApplications.Messages.ActiveTeacherNotLinked"));
        if (!await db.AcademicTerms.AnyAsync(
                x => x.Id == request.AcademicTermId && x.IsEnabled && !x.IsArchived,
                cancellationToken))
            return ValidationProblem(SharedResourceText.Get("CourseSelection.Errors.TheSelectedTermDoesNotExistOrIsDisabled"));
        if (!await db.Courses.AnyAsync(
                x => x.Id == request.CourseId && x.IsEnabled && !x.IsArchived,
                cancellationToken))
            return ValidationProblem(SharedResourceText.Get("TeacherCourseApplications.Messages.CourseUnavailable"));

        var application = await db.TeacherCourseApplications
            .FirstOrDefaultAsync(x =>
                x.AcademicTermId == request.AcademicTermId &&
                x.TeacherId == teacher.Id &&
                x.CourseId == request.CourseId,
                cancellationToken);
        if (application is not null &&
            application.Status is TeacherCourseApplicationStatus.Pending or
                TeacherCourseApplicationStatus.Approved)
            return ConflictProblem(SharedResourceText.Get("TeacherCourseApplications.Messages.ApplicationAlreadySubmittedOrApproved"));
        if (application is null)
        {
            application = new TeacherCourseApplication
            {
                AcademicTermId = request.AcademicTermId,
                TeacherId = teacher.Id,
                CourseId = request.CourseId
            };
            db.TeacherCourseApplications.Add(application);
        }
        application.Status = TeacherCourseApplicationStatus.Pending;
        application.Statement = Normalize(request.Statement);
        application.ReviewComment = null;
        application.SubmittedAt = DateTime.UtcNow;
        application.ReviewedAt = null;
        application.ReviewedByUserId = null;
        await db.SaveChangesAsync(cancellationToken);
        return Created(string.Empty, new { application.Id });
    }

    [HttpDelete("mine/{id:guid}")]
    [Authorize(Roles = SystemRoles.Teacher)]
    public async Task<ActionResult> Withdraw(Guid id, CancellationToken cancellationToken)
    {
        var teacher = await CurrentTeacherAsync(cancellationToken);
        if (teacher is null) return ConflictProblem(SharedResourceText.Get("TeacherCourseApplications.Messages.ActiveTeacherNotLinked"));
        var application = await db.TeacherCourseApplications.FirstOrDefaultAsync(
            x => x.Id == id && x.TeacherId == teacher.Id,
            cancellationToken);
        if (application is null) return NotFound();
        if (application.Status != TeacherCourseApplicationStatus.Pending)
            return ConflictProblem(SharedResourceText.Get("TeacherCourseApplications.Messages.OnlyPendingCanWithdraw"));
        application.Status = TeacherCourseApplicationStatus.Withdrawn;
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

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

        var source = ScopedApplications().AsNoTracking();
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
        CancellationToken cancellationToken)
    {
        if (!await db.AcademicTerms.AnyAsync(
                x => x.Id == request.AcademicTermId && x.IsEnabled && !x.IsArchived,
                cancellationToken))
            return ValidationProblem(SharedResourceText.Get("CourseSelection.Errors.TheSelectedTermDoesNotExistOrIsDisabled"));
        if (!await db.Courses.AnyAsync(
                x => x.Id == request.CourseId && x.IsEnabled && !x.IsArchived,
                cancellationToken))
            return ValidationProblem(SharedResourceText.Get("TeacherCourseApplications.Messages.CourseUnavailable"));

        var teachers = db.Teachers.Where(x =>
            x.Id == request.TeacherId &&
            x.Status == TeacherStatus.Active && !x.IsArchived);
        var collegeId = currentUserDataScope.Current.RestrictedCollegeId;
        if (collegeId.HasValue)
            teachers = teachers.Where(x => x.CollegeId == collegeId.Value);
        if (!await teachers.AnyAsync(cancellationToken))
            return ValidationProblem(SharedResourceText.Get("TeacherCourseApplications.Messages.TeacherUnavailable"));

        var application = await db.TeacherCourseApplications
            .FirstOrDefaultAsync(x =>
                x.AcademicTermId == request.AcademicTermId &&
                x.TeacherId == request.TeacherId &&
                x.CourseId == request.CourseId,
                cancellationToken);
        if (application?.Status == TeacherCourseApplicationStatus.Approved)
            return ConflictProblem(SharedResourceText.Get("TeacherCourseApplications.Messages.TeacherAlreadyQualified"));

        if (application is null)
        {
            application = new TeacherCourseApplication
            {
                AcademicTermId = request.AcademicTermId,
                TeacherId = request.TeacherId,
                CourseId = request.CourseId,
                SubmittedAt = DateTime.UtcNow
            };
            db.TeacherCourseApplications.Add(application);
        }

        application.Status = TeacherCourseApplicationStatus.Approved;
        application.ReviewComment = Normalize(request.Comment) ?? "学院直接分配";
        application.ReviewedAt = DateTime.UtcNow;
        application.ReviewedByUserId = currentUserDataScope.Current.UserId;
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent
        {
            Type = "TeacherCourseApplication", ApprovalId = application.Id,
            ReviewerUserId = currentUserDataScope.Current.UserId, ReviewedAt = application.ReviewedAt.Value,
            Approved = true, Comment = application.ReviewComment
        });
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { application.Id });
    }

    [HttpPost("{id:guid}/review")]
    [Authorize(Roles = ReviewRoles)]
    public async Task<ActionResult> Review(
        Guid id,
        TeacherCourseReviewRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Status is not (
            TeacherCourseApplicationStatus.Approved or
            TeacherCourseApplicationStatus.Rejected))
            return ValidationProblem(SharedResourceText.Get("TeacherCourseApplications.Messages.InvalidReviewDecision"));
        var application = await ScopedApplications()
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (application is null) return NotFound();
        if (application.Status != TeacherCourseApplicationStatus.Pending)
            return ConflictProblem(SharedResourceText.Get("TeacherCourseApplications.Messages.OnlyPendingCanReview"));
        application.Status = request.Status;
        application.ReviewComment = Normalize(request.ReviewComment);
        application.ReviewedAt = DateTime.UtcNow;
        application.ReviewedByUserId = currentUserDataScope.Current.UserId;
        db.ApprovalReviewEvents.Add(new ApprovalReviewEvent
        {
            Type = "TeacherCourseApplication", ApprovalId = application.Id,
            ReviewerUserId = currentUserDataScope.Current.UserId, ReviewedAt = application.ReviewedAt.Value,
            Approved = request.Status == TeacherCourseApplicationStatus.Approved, Comment = application.ReviewComment
        });
        await db.SaveChangesAsync(cancellationToken);
        return NoContent();
    }

    [HttpGet("eligible")]
    [Authorize(Roles = ReviewRoles)]
    public async Task<ActionResult> GetEligible(
        Guid academicTermId,
        Guid courseId,
        CancellationToken cancellationToken)
    {
        var source = ScopedApplications().AsNoTracking()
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

    private IQueryable<TeacherCourseApplication> ScopedApplications()
    {
        var source = db.TeacherCourseApplications.AsQueryable();
        var collegeId = currentUserDataScope.Current.RestrictedCollegeId;
        return collegeId.HasValue
            ? source.Where(x => x.Teacher!.CollegeId == collegeId.Value)
            : source;
    }

    private Task<Teacher?> CurrentTeacherAsync(CancellationToken cancellationToken)
    {
        var userId = currentUserDataScope.Current.UserId;
        return db.Teachers.FirstOrDefaultAsync(
            x => x.UserId == userId && x.Status == TeacherStatus.Active && !x.IsArchived,
            cancellationToken);
    }

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get(null, "Errors.OperationFailed.Title"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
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
