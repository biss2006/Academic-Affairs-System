using Jiaowu.Api.Modules.Operations.Contracts;
using Jiaowu.Api.Modules.Operations.Application.Commands;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Route("api/licenses")]
public sealed class LicensesController(AppDbContext db, IConfiguration configuration, IHttpClientFactory httpClientFactory) : ControllerBase
{
    private LicenseActivation Activation => new(db, configuration, httpClientFactory);

    private ActionResult<LicenseStatus> Respond(ActivationOutcome outcome) => outcome switch
    {
        ActivationOutcome.Activated result => Ok(result.Status),
        ActivationOutcome.Invalid error => BadRequest(new { message = error.Message }),
        ActivationOutcome.Unavailable error => StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = error.Message }),
        ActivationOutcome.RemoteFailure error => StatusCode(StatusCodes.Status502BadGateway, new { message = error.Message }),
        _ => throw new InvalidOperationException()
    };

    [AllowAnonymous]
    [HttpGet("status")]
    public async Task<ActionResult<LicenseStatus>> GetStatus(CancellationToken cancellationToken) =>
        Ok(await Activation.GetStatus(cancellationToken));

    [Authorize(Roles = SystemRoles.SuperAdmin)]
    [HttpPost("online-activate")]
    public async Task<ActionResult<LicenseStatus>> OnlineActivate(OnlineLicenseRequest request, CancellationToken cancellationToken) =>
        Respond(await Activation.OnlineActivate(request, cancellationToken));

    [Authorize(Roles = SystemRoles.SuperAdmin)]
    [HttpPost("activate")]
    public async Task<ActionResult<LicenseStatus>> Activate(
        ActivateLicenseRequest request, CancellationToken cancellationToken) =>
        Respond(await Activation.Activate(request, cancellationToken));
}
