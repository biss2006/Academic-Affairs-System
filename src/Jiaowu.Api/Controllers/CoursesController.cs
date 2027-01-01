using Jiaowu.Api.Modules.BaseData.Contracts;
using Jiaowu.Api.Modules.BaseData.Application;
using Jiaowu.Api.Modules.BaseData.Application.Queries;
using Jiaowu.Api.Modules.BaseData.Application.Commands;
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
[Authorize]
[Route("api/courses")]
public sealed class CoursesController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IAppCache cache) : ControllerBase
{
    private const string WriteRoles =
        SystemRoles.SuperAdmin + "," +
        SystemRoles.AcademicAdmin + "," +
        SystemRoles.CollegeAdmin;

    private readonly CourseQueries queries = new(db, currentUserDataScope);
    private readonly CourseCommands commands = new(db, currentUserDataScope, cache);

    [HttpGet]
    public async Task<ActionResult<CursorPagedResult<object>>> Get(
        string? cursor = null,
        int pageSize = 20,
        string? keyword = null,
        Guid? collegeId = null,
        Guid? categoryId = null,
        CourseNature? nature = null,
        bool? isEnabled = null,
        CancellationToken cancellationToken = default,
        bool? isArchived = null)
    {
        pageSize = Math.Clamp(pageSize, 10, 100);
        if (!CursorToken.TryDecode<CourseQueries.CourseCursor>(cursor, out var after))
            return BadRequest(SharedResourceText.Get("Courses.Messages.InvalidCursor"));
        return Ok(await queries.Get(after, pageSize, keyword, collegeId, categoryId, nature, isEnabled,
            cancellationToken, isArchived));
    }

    [HttpGet("options")]
    public async Task<ActionResult<object>> GetOptions(
        Guid? collegeId = null,
        CourseNature? nature = null,
        string? keyword = null,
        CancellationToken cancellationToken = default) =>
        Ok(await queries.GetOptions(collegeId, nature, keyword, cancellationToken));

    [HttpPost]
    [Authorize(Roles = WriteRoles)]
    public async Task<ActionResult> Create(
        CourseRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.Create(request, cancellationToken));

    [HttpPut("{id:guid}")]
    [Authorize(Roles = WriteRoles)]
    public async Task<ActionResult> Update(
        Guid id,
        CourseRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.Update(id, request, cancellationToken));

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = WriteRoles)]
    public async Task<ActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        Respond(await commands.Delete(id, cancellationToken));

    private ActionResult Respond(CatalogResult result) => result.Status switch
    {
        CatalogStatus.Created => Created(string.Empty, result.Value),
        CatalogStatus.Saved => NoContent(),
        CatalogStatus.Missing => NotFound(),
        CatalogStatus.Forbidden => Forbid(),
        CatalogStatus.Invalid => ValidationProblem(detail: result.Detail),
        CatalogStatus.Conflict => Conflict(new ProblemDetails { Detail = result.Detail, Status = 409 }),
        CatalogStatus.Referenced => Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get(null, "Errors.OperationFailed.Title"),
            Detail = SharedResourceText.Get("Courses.Messages.DuplicateCodeOrReferenced"),
            Status = StatusCodes.Status409Conflict
        }),
        _ => throw new InvalidOperationException()
    };
}
