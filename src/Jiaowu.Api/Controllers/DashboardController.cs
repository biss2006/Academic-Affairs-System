using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Dashboard.Contracts;
using Jiaowu.Api.Modules.Dashboard.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/dashboard")]
public sealed class DashboardController(
    AppDbContext db,
    ICurrentUserDataScope currentUserDataScope,
    IStringLocalizer<SharedResource> localizer) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<DashboardResponse>> Get(
        CancellationToken cancellationToken) =>
        Ok(await new DashboardOverviewQuery(db, localizer).GetAsync(currentUserDataScope.Current, cancellationToken));

    [HttpGet("greeting")]
    public async Task<ActionResult<DashboardGreeting>> GetGreeting(
        CancellationToken cancellationToken) =>
        Ok(await new DashboardGreetingQuery(db, localizer).GetAsync(currentUserDataScope.Current, cancellationToken));
}
