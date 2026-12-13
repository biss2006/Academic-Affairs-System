using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Approvals.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Jiaowu.Api.Modules.Approvals.Application.Commands;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SuperAdmin)]
[Route("api/approval-application-windows")]
public sealed class ApprovalApplicationWindowsController(AppDbContext db) : ControllerBase
{
    public static readonly string[] Types = [.. ApprovalWindowQueries.Types];

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok(await ApprovalWindowQueries.ListAsync(db, ct));

    [HttpPut("{type}")]
    public async Task<IActionResult> Put(string type, ApprovalApplicationWindowRequest request, CancellationToken ct)
    {
        var result = await new ApprovalSettingsCommand(db).SaveWindowAsync(type, request.StartsAt, request.EndsAt, ct);
        return result switch
        {
            ApprovalSettingResult.UnknownType => NotFound(),
            ApprovalSettingResult.Invalid error => BadRequest(new { message = error.Message }),
            ApprovalSettingResult.Saved => NoContent(),
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };
    }

    public static Task<bool> IsOpenAsync(AppDbContext db, string type, DateTime nowUtc, CancellationToken ct) =>
        ApprovalWindowQueries.IsOpenAsync(db, type, nowUtc, ct);
}

public sealed record ApprovalApplicationWindowRequest(DateTimeOffset? StartsAt, DateTimeOffset? EndsAt);

[AttributeUsage(AttributeTargets.Method)]
public sealed class ApprovalWindowAttribute(string type) : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        // These endpoints also save drafts or perform review transitions.
        if ((type == "CourseAdjustment" && context.ActionArguments.Values.Any(x => x is CourseAdjustmentRequest { Submit: false })) ||
            (type == "StudentDiscipline" && context.ActionArguments.Values.Any(x => x is TransitionInput { State: not StudentDisciplineState.Submitted })))
        {
            await next();
            return;
        }
        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        if (!await ApprovalWindowQueries.IsOpenAsync(db, type, DateTime.UtcNow, context.HttpContext.RequestAborted))
        {
            context.Result = new ConflictObjectResult(new ProblemDetails { Status = 409, Title = SharedResourceText.Get("ApprovalApplicationWindows.Messages.WindowClosed"), Detail = SharedResourceText.Get("ApprovalApplicationWindows.Messages.WindowClosed") });
            return;
        }
        await next();
    }
}
