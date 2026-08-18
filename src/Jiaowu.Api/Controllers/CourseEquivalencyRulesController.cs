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
            return ValidationProblem("被替代课程和替代课程不能相同。");
        var collegeId = scope.Current.RestrictedCollegeId;
        if (!await ScopedCourses(collegeId).AnyAsync(x => x.Id == request.OriginalCourseId, token) ||
            !await db.Courses.AnyAsync(x => x.Id == request.SubstituteCourseId, token))
            return Forbid();
        if (request.MajorId.HasValue && !await db.Majors.AnyAsync(x => x.Id == request.MajorId && (!collegeId.HasValue || x.CollegeId == collegeId), token))
            return ValidationProblem("适用专业不在当前维护范围内。");
        var rule = new CourseEquivalencyRule { OriginalCourseId = request.OriginalCourseId, SubstituteCourseId = request.SubstituteCourseId,
            MajorId = request.MajorId, EffectiveGrade = request.EffectiveGrade, IsEnabled = request.IsEnabled, Notes = request.Notes?.Trim() };
        db.CourseEquivalencyRules.Add(rule);
        try { await db.SaveChangesAsync(token); }
        catch (DbUpdateException) { return Conflict(new ProblemDetails { Title = "相同适用范围的等价课程规则已存在。", Status = StatusCodes.Status409Conflict }); }
        return Created($"api/course-equivalency-rules/{rule.Id}", new { rule.Id });
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult> Update(Guid id, CourseEquivalencyRuleRequest request, CancellationToken token)
    {
        var rule = await Scoped(scope.Current.RestrictedCollegeId).FirstOrDefaultAsync(x => x.Id == id, token);
        if (rule is null) return NotFound();
        if (request.OriginalCourseId != rule.OriginalCourseId || request.SubstituteCourseId != rule.SubstituteCourseId)
            return ValidationProblem("为保证申请留痕，已建立的规则不能改写课程关系；请停用后新建规则。");
        var collegeId = scope.Current.RestrictedCollegeId;
        if (request.MajorId.HasValue && !await db.Majors.AnyAsync(x => x.Id == request.MajorId && (!collegeId.HasValue || x.CollegeId == collegeId), token))
            return ValidationProblem("适用专业不在当前维护范围内。");
        rule.MajorId = request.MajorId; rule.EffectiveGrade = request.EffectiveGrade; rule.IsEnabled = request.IsEnabled; rule.Notes = request.Notes?.Trim();
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    private IQueryable<CourseEquivalencyRule> Scoped(Guid? collegeId) => collegeId.HasValue
        ? db.CourseEquivalencyRules.Where(x => x.OriginalCourse!.CollegeId == collegeId.Value)
        : db.CourseEquivalencyRules;
    private IQueryable<Course> ScopedCourses(Guid? collegeId) => collegeId.HasValue
        ? db.Courses.Where(x => x.CollegeId == collegeId.Value) : db.Courses;
}

public sealed record CourseEquivalencyRuleRequest(Guid OriginalCourseId, Guid SubstituteCourseId, Guid? MajorId, int? EffectiveGrade, bool IsEnabled, [MaxLength(500)] string? Notes);
