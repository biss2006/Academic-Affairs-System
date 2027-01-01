using Jiaowu.Api.Modules.Personnel.Contracts;
using Jiaowu.Api.Modules.Personnel.Application;
using Jiaowu.Api.Modules.Personnel.Application.Queries;
using Jiaowu.Api.Modules.Personnel.Application.Commands;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.Student)]
[Route("api/student/profile")]
public sealed class StudentProfileController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IAppCache cache) : ControllerBase
{
    private readonly StudentProfileQueries queries = new(db, currentUserDataScope);
    private readonly StudentProfileCommands commands = new(db, currentUserDataScope, cache);

    [HttpGet]
    public async Task<ActionResult<StudentProfileDto>> Get(
        CancellationToken cancellationToken) =>
        Respond(await queries.Get(cancellationToken));

    [HttpPut]
    public async Task<IActionResult> Update(
        StudentProfileUpdateRequest request,
        CancellationToken cancellationToken) =>
        Respond(await commands.Update(request, cancellationToken));

    private ActionResult Respond(PeopleResult result) => result.Status switch
    {
        PeopleStatus.Found => Ok(result.Value),
        PeopleStatus.Missing => NotFound(),
        PeopleStatus.Bad => BadRequest(result.Value),
        PeopleStatus.MessageConflict => Conflict(result.Value),
        PeopleStatus.Conflict => Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get("StudentProfile.Messages.SaveFailed"),
            Detail = result.Detail,
            Status = StatusCodes.Status409Conflict
        }),
        _ => throw new InvalidOperationException()
    };
}
