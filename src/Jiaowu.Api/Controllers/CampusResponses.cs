using Jiaowu.Api.Modules.CampusServices.Application;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

internal static class CampusResponses
{
    public static ActionResult Respond(this ControllerBase controller, CampusResult result) => result.Status switch
    {
        CampusStatus.Success => controller.Ok(result.Value),
        CampusStatus.Saved => controller.NoContent(),
        CampusStatus.Missing => controller.NotFound(),
        CampusStatus.Forbidden => controller.Forbid(),
        CampusStatus.Invalid when result.Value is null => controller.BadRequest(),
        CampusStatus.Invalid => controller.BadRequest(result.Value),
        CampusStatus.Conflict => controller.Conflict(result.Value),
        _ => throw new InvalidOperationException()
    };
}
