using Jiaowu.Api.Modules.Scheduling.Contracts;
using Jiaowu.Api.Modules.Scheduling.Application.Commands;
using Jiaowu.Api.Modules.Scheduling.Application;
using Jiaowu.Api.Modules.Scheduling.Application.Queries;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = ManagementRoles)]
[Route("api/teaching-tasks")]
public sealed class TeachingTasksController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IAppCache cache) : ControllerBase
{
    private const string ManagementRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin;
    private const string SchoolManagementRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin;

    private readonly MoodleCourseCommands moodle = new(db, currentUserDataScope);
    private readonly TeachingTaskCommands commands = new(db, currentUserDataScope, cache);
    private readonly TeachingTaskQueries queries = new(db, currentUserDataScope);

    [HttpGet]
    public async Task<ActionResult<CursorPagedResult<object>>> Get(
        string? cursor = null,
        int pageSize = 20,
        string? keyword = null,
        Guid? academicTermId = null,
        Guid? collegeId = null,
        TeachingTaskStatus? status = null,
        CancellationToken cancellationToken = default,
        string? teacherKeyword = null,
        string? classKeyword = null)
    {
        pageSize = Math.Clamp(pageSize, 10, 100);
        if (!CursorToken.TryDecode<TeachingTaskQueries.TaskCursor>(cursor, out var after))
            return BadRequest(SharedResourceText.Get("TeachingTasks.Messages.InvalidCursor"));
        return Ok(await queries.Get(after, pageSize, keyword, academicTermId, collegeId, status,
            cancellationToken, teacherKeyword, classKeyword));
    }

    [HttpPut("{id:guid}/moodle-course")]
    public async Task<ActionResult> SetMoodleCourse(Guid id, MoodleCourseLinkRequest request, CancellationToken cancellationToken) =>
        Respond(await moodle.Set(id, request.Url, cancellationToken));

    [HttpGet("moodle-course/batch-preview")]
    public async Task<ActionResult> PreviewMoodleCourseBatch(Guid academicTermId, Guid courseId, CancellationToken cancellationToken) =>
        Respond(await queries.PreviewMoodleCourseBatch(academicTermId, courseId, cancellationToken));

    [HttpPut("moodle-course/batch")]
    public async Task<ActionResult> SetMoodleCourseBatch(MoodleCourseBatchRequest request, CancellationToken cancellationToken) =>
        Respond(await moodle.SetBatch(request.AcademicTermId, request.CourseId, request.Url, cancellationToken));

    private ActionResult Respond(ScheduleResult result) => result.Status switch
    {
        ScheduleStatus.Created => Created(string.Empty, result.Value),
        ScheduleStatus.Conflict when result.Detail is { } detail => ConflictProblem(detail),
        ScheduleStatus.Missing => NotFound(),
        ScheduleStatus.Denied => Forbid(),
        ScheduleStatus.Invalid when result.Detail is { } detail => ValidationProblem(detail),
        ScheduleStatus.Updated when result.Value is null => NoContent(),
        ScheduleStatus.Found or ScheduleStatus.Updated => Ok(result.Value),
        _ => throw new ArgumentOutOfRangeException(nameof(result))
    };

    [HttpGet("options")]
    public async Task<ActionResult> GetOptions(
        Guid academicTermId,
        TeachingTaskStatus status = TeachingTaskStatus.Published,
        CancellationToken cancellationToken = default) =>
        Ok(await queries.GetOptions(academicTermId, status, cancellationToken));

    [HttpGet("{id:guid}")]
    public async Task<ActionResult> GetOne(Guid id, CancellationToken cancellationToken)
    {
        var result = await queries.GetOne(id, cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost]
    public async Task<ActionResult> Create(
        TeachingTaskRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.Create(request, cancellationToken));

    [HttpPut("{id:guid}")]
    public async Task<ActionResult> Update(
        Guid id,
        TeachingTaskRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.Update(id, request, cancellationToken));

    [HttpDelete("{id:guid}")]
    public async Task<ActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        Respond(await commands.Delete(id, cancellationToken));

    [HttpPost("{id:guid}/publish")]
    public async Task<ActionResult> Publish(Guid id, CancellationToken cancellationToken) =>
        Respond(await commands.Publish(id, cancellationToken));

    [HttpPost("{id:guid}/close")]
    public async Task<ActionResult> Close(Guid id, CancellationToken cancellationToken) =>
        Respond(await commands.Close(id, cancellationToken));

    [HttpPost("{id:guid}/unarchive")]
    public async Task<ActionResult> Unarchive(Guid id, CancellationToken cancellationToken) =>
        Respond(await commands.Unarchive(id, cancellationToken));

    [HttpPost("batch")]
    public async Task<ActionResult> Batch(
        TeachingTaskBatchRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.Batch(request, cancellationToken));

    [HttpPost("generate-public-course")]
    [Authorize(Roles = SchoolManagementRoles)]
    public async Task<ActionResult> GeneratePublicCourseTasks(
        PublicCourseTaskGenerationRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.GeneratePublicCourseTasks(request, cancellationToken));

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get(null, "Errors.OperationFailed.Title"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });
}
