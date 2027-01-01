using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Modules.Personnel.Contracts;
using Jiaowu.Api.Modules.Personnel.Application;
using Jiaowu.Api.Modules.Personnel.Application.Queries;
using Jiaowu.Api.Modules.Personnel.Application.Commands;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/student-identity-changes")]
public sealed class StudentIdentityChangesController(AppDbContext db, ICurrentUserDataScope scope, IAppCache cache) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin + "," + SystemRoles.CollegeAdmin;

    private readonly IdentityChangeQueries queries = new(db, scope);
    private readonly IdentityChangeCommands commands = new(db, scope, cache);

    [HttpGet("mine")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<IActionResult> Mine(CancellationToken ct) =>
        Respond(await queries.Mine(ct));

    [HttpGet("pending")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> Pending(CancellationToken ct) =>
        Respond(await queries.Pending(ct));

    [HttpPost("{id:guid}/review")]
    [Authorize(Roles = Managers)]
    public async Task<IActionResult> Review(Guid id, IdentityReviewRequest request, CancellationToken ct) =>
        Respond(await commands.Review(id, request, ct));

    private ActionResult Respond(PeopleResult result) => result.Status switch
    {
        PeopleStatus.Found => Ok(result.Value),
        PeopleStatus.Saved => NoContent(),
        PeopleStatus.Missing => NotFound(),
        PeopleStatus.Forbidden => Forbid(),
        PeopleStatus.Bad => BadRequest(result.Value),
        PeopleStatus.MessageConflict => Conflict(result.Value),
        _ => throw new InvalidOperationException()
    };
}
