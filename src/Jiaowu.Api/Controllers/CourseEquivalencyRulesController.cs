using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.CollegeAdmin)]
[Route("api/course-equivalency-rules")]
public sealed class CourseEquivalencyRulesController(
    AppDbContext db,
    ICurrentUserDataScope scope) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> Get(CancellationToken token)
    {
        var collegeId = scope.Current.RestrictedCollegeId;
        return Ok(await Scoped(collegeId).AsNoTracking()
            .OrderByDescending(x => x.IsEnabled).ThenBy(x => x.OriginalCourse!.Code)
            .Select(x => new { x.Id, x.OriginalCourseId, OriginalCourseCode = x.OriginalCourse!.Code,
                OriginalCourseName = x.OriginalCourse.Name, x.SubstituteCourseId,
                SubstituteCourseCode = x.SubstituteCourse!.Code, SubstituteCourseName = x.SubstituteCourse.Name,
                x.MajorId, MajorName = x.Major == null ? null : x.Major.Name, x.EffectiveGrade, x.IsEnabled, x.Notes, x.UpdatedAt })
            .ToListAsync(token));
    }

    [HttpPost]
    public async Task<ActionResult> Create(CourseEquivalencyRuleRequest request, CancellationToken token)
    {
        if (request.OriginalCourseId == request.SubstituteCourseId)
            return ValidationProblem(SharedResourceText.Get("Approvals.Substitution.CoursesMustDiffer"));
        var collegeId = scope.Current.RestrictedCollegeId;
        if (!await ScopedCourses(collegeId).AnyAsync(x => x.Id == request.OriginalCourseId, token) ||
            !await db.Courses.AnyAsync(x => x.Id == request.SubstituteCourseId, token))
            return Forbid();
        if (request.MajorId.HasValue && !await db.Majors.AnyAsync(x => x.Id == request.MajorId && (!collegeId.HasValue || x.CollegeId == collegeId), token))
            return ValidationProblem(SharedResourceText.Get("CourseEquivalencyRules.Messages.MajorOutsideScope"));
        if (await HasSameScopeRuleAsync(request, null, token))
            return ConflictProblem();
        var rule = new CourseEquivalencyRule { OriginalCourseId = request.OriginalCourseId, SubstituteCourseId = request.SubstituteCourseId,
            MajorId = request.MajorId, EffectiveGrade = request.EffectiveGrade, IsEnabled = request.IsEnabled, Notes = request.Notes?.Trim() };
        db.CourseEquivalencyRules.Add(rule);
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException) { return Conflict(new ProblemDetails { Title = SharedResourceText.Get("CourseEquivalencyRules.Messages.ScopeRuleExists"), Status = StatusCodes.Status409Conflict }); }
        return Created($"api/course-equivalency-rules/{rule.Id}", new { rule.Id });
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult> Update(Guid id, CourseEquivalencyRuleRequest request, CancellationToken token)
    {
        var rule = await Scoped(scope.Current.RestrictedCollegeId).FirstOrDefaultAsync(x => x.Id == id, token);
        if (rule is null) return NotFound();
        if (request.OriginalCourseId != rule.OriginalCourseId || request.SubstituteCourseId != rule.SubstituteCourseId)
            return ValidationProblem(SharedResourceText.Get("CourseEquivalencyRules.Messages.CourseRelationshipImmutable"));
        var collegeId = scope.Current.RestrictedCollegeId;
        if (request.MajorId.HasValue && !await db.Majors.AnyAsync(x => x.Id == request.MajorId && (!collegeId.HasValue || x.CollegeId == collegeId), token))
            return ValidationProblem(SharedResourceText.Get("CourseEquivalencyRules.Messages.MajorOutsideScope"));
        if (await HasSameScopeRuleAsync(request, id, token))
            return ConflictProblem();
        rule.MajorId = request.MajorId; rule.EffectiveGrade = request.EffectiveGrade; rule.IsEnabled = request.IsEnabled; rule.Notes = request.Notes?.Trim();
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    public async Task<ActionResult> Delete(Guid id, CancellationToken token)
    {
        var rule = await Scoped(scope.Current.RestrictedCollegeId)
            .FirstOrDefaultAsync(x => x.Id == id, token);
        if (rule is null) return NotFound();
        if (await db.CourseSubstitutions.AnyAsync(
                x => x.CourseEquivalencyRuleId == id, token))
            return Conflict(new ProblemDetails
            {
                Title = SharedResourceText.Get("CourseEquivalencyRules.Messages.ReferencedRuleCannotDelete"),
                Status = StatusCodes.Status409Conflict
            });
        db.CourseEquivalencyRules.Remove(rule);
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    private Task<bool> HasSameScopeRuleAsync(
        CourseEquivalencyRuleRequest request,
        Guid? exceptId,
        CancellationToken token) => db.CourseEquivalencyRules.AnyAsync(x =>
            x.OriginalCourseId == request.OriginalCourseId &&
            x.SubstituteCourseId == request.SubstituteCourseId &&
            x.MajorId == request.MajorId &&
            x.EffectiveGrade == request.EffectiveGrade &&
            (!exceptId.HasValue || x.Id != exceptId.Value), token);

    private static ConflictObjectResult ConflictProblem() =>
        new(new ProblemDetails
        {
            Title = SharedResourceText.Get("CourseEquivalencyRules.Messages.ScopeRuleExists"),
            Status = StatusCodes.Status409Conflict
        });

    private IQueryable<CourseEquivalencyRule> Scoped(Guid? collegeId) => collegeId.HasValue
        ? db.CourseEquivalencyRules.Where(x => x.OriginalCourse!.CollegeId == collegeId.Value)
        : db.CourseEquivalencyRules;
    private IQueryable<Course> ScopedCourses(Guid? collegeId) => collegeId.HasValue
        ? db.Courses.Where(x => x.CollegeId == collegeId.Value) : db.Courses;
}

public sealed record CourseEquivalencyRuleRequest(Guid OriginalCourseId, Guid SubstituteCourseId, Guid? MajorId, int? EffectiveGrade, bool IsEnabled, [MaxLength(500)] string? Notes);
