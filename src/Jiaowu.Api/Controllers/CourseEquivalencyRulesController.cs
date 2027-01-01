using Jiaowu.Api.Modules.Teaching.Application.Commands;
using Jiaowu.Api.Modules.Teaching.Contracts;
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
        return Ok(await Commands.Scoped(collegeId).AsNoTracking()
            .OrderByDescending(x => x.IsEnabled).ThenBy(x => x.OriginalCourse!.Code)
            .Select(x => new { x.Id, x.OriginalCourseId, OriginalCourseCode = x.OriginalCourse!.Code,
                OriginalCourseName = x.OriginalCourse.Name, x.SubstituteCourseId,
                SubstituteCourseCode = x.SubstituteCourse!.Code, SubstituteCourseName = x.SubstituteCourse.Name,
                x.MajorId, MajorName = x.Major == null ? null : x.Major.Name, x.EffectiveGrade, x.IsEnabled, x.Notes, x.UpdatedAt })
            .ToListAsync(token));
    }

    private EquivalencyCommands Commands => new(db, scope);

    private ActionResult Respond(EquivalencyResult result) => result switch
    {
        EquivalencyResult.Missing => NotFound(),
        EquivalencyResult.Denied => Forbid(),
        EquivalencyResult.Saved => NoContent(),
        EquivalencyResult.Invalid error => ValidationProblem(error.Detail),
        EquivalencyResult.Conflict error => Conflict(new ProblemDetails { Title = error.Title, Status = 409 }),
        EquivalencyResult.Created rule => Created($"api/course-equivalency-rules/{rule.Id}", new { rule.Id }),
        _ => throw new InvalidOperationException()
    };

    [HttpPost]
    public async Task<ActionResult> Create(CourseEquivalencyRuleRequest request, CancellationToken token) =>
        Respond(await Commands.CreateAsync(request, token));

    [HttpPut("{id:guid}")]
    public async Task<ActionResult> Update(Guid id, CourseEquivalencyRuleRequest request, CancellationToken token) =>
        Respond(await Commands.UpdateAsync(id, request, token));

    [HttpDelete("{id:guid}")]
    public async Task<ActionResult> Delete(Guid id, CancellationToken token) =>
        Respond(await Commands.DeleteAsync(id, token));
}
