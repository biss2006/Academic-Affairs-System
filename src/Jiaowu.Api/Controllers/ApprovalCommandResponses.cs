using Jiaowu.Api.Modules.Approvals.Application.Commands;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

internal static class ApprovalCommandResponses
{
    public static ActionResult ApprovalResponse(this ControllerBase controller,
        ApprovalCommandResult result, Func<string, ActionResult> conflict) => result switch
    {
        { Status: ApprovalCommandStatus.Updated } => controller.NoContent(),
        { Status: ApprovalCommandStatus.Created, Id: { } id } => controller.Created(string.Empty, new { Id = id }),
        { Status: ApprovalCommandStatus.Assigned, Id: { } id } => controller.Ok(new { Id = id }),
        { Status: ApprovalCommandStatus.Missing } => controller.NotFound(),
        { Status: ApprovalCommandStatus.Forbidden } => controller.Forbid(),
        { Status: ApprovalCommandStatus.Invalid, Detail: { } detail } => controller.ValidationProblem(detail: detail),
        { Status: ApprovalCommandStatus.Conflict, Detail: { } detail } => conflict(detail),
        _ => throw new InvalidOperationException($"Unexpected approval command result: {result.Status}")
    };

    // Campus registration and approval settings use a message envelope for errors.
    public static ActionResult CampusResponse(this ControllerBase controller, ApprovalCommandResult result) => result switch
    {
        CampusApplicationCreated { Id: { } id } created =>
            controller.Created($"api/campus-registrations/applications/{id}", new { Id = id, Status = created.ApplicationStatus }),
        _ => controller.ApprovalMessageResponse(result)
    };

    public static ActionResult ApprovalMessageResponse(this ControllerBase controller, ApprovalCommandResult result) => result switch
    {
        { Status: ApprovalCommandStatus.Invalid, Detail: { } detail } => controller.BadRequest(new { message = detail }),
        _ => controller.ApprovalResponse(result, message => controller.Conflict(new { message }))
    };
}
