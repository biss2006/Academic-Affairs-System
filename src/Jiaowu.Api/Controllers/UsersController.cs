using Jiaowu.Api.Modules.Personnel.Contracts;
using Jiaowu.Api.Modules.Personnel.Application;
using Jiaowu.Api.Modules.Personnel.Application.Queries;
using Jiaowu.Api.Modules.Personnel.Application.Commands;
using Jiaowu.Api.Infrastructure.Localization;
using System.Security.Claims;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Policy = AppPermissions.UsersManage)]
[Route("api/users")]
public sealed class UsersController(
    AppDbContext db,
    UserManager<ApplicationUser> userManager,
    RoleManager<ApplicationRole> roleManager,
    IAppCache cache) : ControllerBase
{
    private readonly UserQueries queries = new(db, userManager, roleManager);
    private UserCommands Commands => new(db, userManager, cache, User.FindFirstValue(ClaimTypes.NameIdentifier));

    [HttpGet]
    public async Task<ActionResult<PagedResult<UserListItem>>> GetUsers(
        int page = 1,
        int pageSize = 20,
        string? keyword = null,
        string? roleName = null,
        Guid? collegeId = null,
        bool? isEnabled = null,
        bool? hasLoggedIn = null,
        CancellationToken cancellationToken = default) =>
        Respond(await queries.GetUsers(page, pageSize, keyword, roleName, collegeId, isEnabled, hasLoggedIn, cancellationToken));

    [HttpGet("roles")]
    public async Task<ActionResult<object>> GetRoles(CancellationToken cancellationToken) =>
        Respond(await queries.GetRoles(cancellationToken));

    [HttpGet("counselor-class-options")]
    public async Task<ActionResult<PagedResult<CounselorClassOption>>> GetCounselorClassOptions(
        Guid collegeId,
        string? keyword = null,
        int page = 1,
        int pageSize = 50,
        CancellationToken cancellationToken = default) =>
        Respond(await queries.GetCounselorClassOptions(collegeId, keyword, page, pageSize, cancellationToken));

    [HttpGet("{id:guid}/counselor-classes")]
    public async Task<ActionResult> GetCounselorClasses(
        Guid id,
        CancellationToken cancellationToken) =>
        Respond(await queries.GetCounselorClasses(id, cancellationToken));

    [HttpPost]
    public async Task<ActionResult> Create(
        CreateUserRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Commands.Create(request, cancellationToken));

    [HttpPut("{id:guid}/status")]
    public async Task<IActionResult> SetStatus(Guid id, SetUserStatusRequest request) =>
        Respond(await Commands.SetStatus(id, request));

    [HttpPut("{id:guid}/roles")]
    public async Task<IActionResult> SetRoles(
        Guid id,
        SetRolesRequest request,
        CancellationToken cancellationToken) =>
        Respond(await Commands.SetRoles(id, request, cancellationToken));

    private ActionResult Respond(PeopleResult result) => result.Status switch
    {
        PeopleStatus.Found => Ok(result.Value),
        PeopleStatus.Created when result.Value is Guid id => CreatedAtAction(nameof(GetUsers), new { id }, new { Id = id }),
        PeopleStatus.Saved => NoContent(),
        PeopleStatus.Missing => NotFound(),
        PeopleStatus.Invalid => ValidationProblem(detail: result.Detail),
        PeopleStatus.Conflict when result.Detail is { } detail => ConflictProblem(detail),
        PeopleStatus.IdentityError when result.Value is IdentityResult error => IdentityValidationProblem(error),
        _ => throw new InvalidOperationException()
    };

    private ActionResult IdentityValidationProblem(IdentityResult result)
    {
        foreach (var error in result.Errors)
            ModelState.AddModelError(error.Code, error.Description);
        return ValidationProblem(ModelState);
    }

    private ActionResult ConflictProblem(string detail) =>
        Conflict(new ProblemDetails
        {
            Title = SharedResourceText.Get("Users.Messages.AccountLinkConflict"),
            Detail = detail,
            Status = StatusCodes.Status409Conflict
        });
}
