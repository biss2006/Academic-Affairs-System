using Jiaowu.Api.Modules.Graduation.Application;
using Jiaowu.Api.Modules.Graduation.Application.Queries;
using Jiaowu.Api.Modules.Graduation.Application.Commands;
using Jiaowu.Api.Modules.Graduation.Contracts;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = ReadRoles)]
[Route("api/curriculum-plans")]
public sealed class CurriculumPlansController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope) : ControllerBase
{
    private const string ReadRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin;

    private readonly CurriculumPlanQueries queries = new(db, currentUserDataScope);
    private readonly CurriculumPlanCommands commands = new(db, currentUserDataScope);

    [HttpGet]
    public async Task<ActionResult<CursorPagedResult<object>>> GetPlans(
        string? cursor = null,
        int pageSize = 20,
        string? keyword = null,
        Guid? collegeId = null,
        Guid? majorId = null,
        int? effectiveGrade = null,
        CurriculumPlanStatus? status = null,
        CancellationToken cancellationToken = default)
    {
        pageSize = Math.Clamp(pageSize, 10, 100);
        if (!CursorToken.TryDecode<CurriculumPlanQueries.PlanCursor>(cursor, out var after))
            return BadRequest(SharedResourceText.Get("CurriculumPlans.Messages.InvalidCursor"));
        return Ok(await queries.GetPlans(after, pageSize, keyword, collegeId, majorId, effectiveGrade, status, cancellationToken));
    }

    [HttpGet("filter-options")]
    public async Task<ActionResult> GetFilterOptions(CancellationToken cancellationToken) =>
        Ok(await queries.GetFilterOptions(cancellationToken));

    [HttpGet("course-options")]
    public async Task<ActionResult> GetCourseOptions(CancellationToken cancellationToken) =>
        Ok(await queries.GetCourseOptions(cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult> GetPlan(Guid id, CancellationToken cancellationToken)
    {
        var plan = await queries.GetPlan(id, cancellationToken);
        return plan is null ? NotFound() : Ok(plan);
    }

    [HttpPost]
    public async Task<ActionResult> Create(
        CurriculumPlanRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.Create(request, cancellationToken));

    [HttpPut("{id:guid}")]
    public async Task<ActionResult> Update(
        Guid id,
        CurriculumPlanRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.Update(id, request, cancellationToken));

    [HttpDelete("{id:guid}")]
    public async Task<ActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        Respond(await commands.Delete(id, cancellationToken));

    [HttpPost("{id:guid}/clone")]
    public async Task<ActionResult> Clone(
        Guid id,
        CloneCurriculumPlanRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.Clone(id, request, cancellationToken));

    [HttpPost("{id:guid}/publish")]
    public async Task<ActionResult> Publish(Guid id, CancellationToken cancellationToken) =>
        Respond(await commands.Publish(id, cancellationToken));

    [HttpPost("{planId:guid}/modules")]
    public async Task<ActionResult> CreateModule(
        Guid planId,
        CurriculumModuleRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.CreateModule(planId, request, cancellationToken));

    [HttpPut("{planId:guid}/modules/{moduleId:guid}")]
    public async Task<ActionResult> UpdateModule(
        Guid planId,
        Guid moduleId,
        CurriculumModuleRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.UpdateModule(planId, moduleId, request, cancellationToken));

    [HttpDelete("{planId:guid}/modules/{moduleId:guid}")]
    public async Task<ActionResult> DeleteModule(
        Guid planId,
        Guid moduleId,
        CancellationToken cancellationToken) =>
        Respond(await commands.DeleteModule(planId, moduleId, cancellationToken));

    [HttpPost("{planId:guid}/modules/{moduleId:guid}/courses")]
    public async Task<ActionResult> AddCourse(
        Guid planId,
        Guid moduleId,
        CurriculumCourseRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.AddCourse(planId, moduleId, request, cancellationToken));

    [HttpPost("{planId:guid}/modules/{moduleId:guid}/course-groups/{groupId:guid}")]
    public async Task<ActionResult> AddCourseGroup(
        Guid planId,
        Guid moduleId,
        Guid groupId,
        CurriculumCourseGroupImportRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.AddCourseGroup(planId, moduleId, groupId, request, cancellationToken));

    [HttpPut("{planId:guid}/modules/{moduleId:guid}/courses/{itemId:guid}")]
    public async Task<ActionResult> UpdateCourse(
        Guid planId,
        Guid moduleId,
        Guid itemId,
        CurriculumCourseRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.UpdateCourse(planId, moduleId, itemId, request, cancellationToken));

    [HttpDelete("{planId:guid}/modules/{moduleId:guid}/courses/{itemId:guid}")]
    public async Task<ActionResult> DeleteCourse(
        Guid planId,
        Guid moduleId,
        Guid itemId,
        CancellationToken cancellationToken) =>
        Respond(await commands.DeleteCourse(planId, moduleId, itemId, cancellationToken));

    private ActionResult Respond(GraduationResult result) => result.Status switch
    {
        GraduationStatus.Saved => NoContent(),
        GraduationStatus.Created => Created(string.Empty, result.Value),
        GraduationStatus.Missing => NotFound(),
        GraduationStatus.Invalid when result.Detail is { } detail => ValidationProblem(detail),
        GraduationStatus.Conflict when result.Detail is { } detail => ConflictProblem(detail),
        _ => throw new InvalidOperationException()
    };

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get(null, "Errors.OperationFailed.Title"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });
}
