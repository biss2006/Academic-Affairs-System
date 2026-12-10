using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SuperAdmin)]
[Route("api/approval-application-windows")]
public sealed class ApprovalApplicationWindowsController(AppDbContext db) : ControllerBase
{
    public static readonly string[] Types = ["CourseExemption", "DeferredExam", "CourseSubstitution", "StudentLeave", "StudentStatusChange", "DormitoryApplication", "AssessmentDeclaration", "AssessmentAppeal", "GradeModification", "CourseAdjustment", "TeacherCourseApplication", "GradeSheet", "GradeSubmissionBatch", "ExperimentGradeSheet", "GradeAppeal", "AttendanceAppeal", "ClassroomReservation", "CampusRegistration", "StudentDiscipline", "TeachingImprovement"];

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var settings = await db.ApprovalApplicationWindows.AsNoTracking().ToListAsync(ct);
        return Ok(Types.Select(type => {
            var item = settings.Find(x => x.ApprovalType == type);
            return new { Type = type, StartsAt = AsOffset(item?.StartsAtUtc), EndsAt = AsOffset(item?.EndsAtUtc) };
        }));
    }

    [HttpPut("{type}")]
    public async Task<IActionResult> Put(string type, ApprovalApplicationWindowRequest request, CancellationToken ct)
    {
        if (!Types.Contains(type, StringComparer.Ordinal)) return NotFound();
        if (request.StartsAt.HasValue && request.EndsAt.HasValue && request.StartsAt >= request.EndsAt)
            return BadRequest(new { message = SharedResourceText.Get("ApprovalApplicationWindows.Messages.EndMustFollowStart") });
        var item = await db.ApprovalApplicationWindows.SingleOrDefaultAsync(x => x.ApprovalType == type, ct);
        if (item is null)
        {
            item = new ApprovalApplicationWindow { ApprovalType = type };
            db.ApprovalApplicationWindows.Add(item);
        }
        item.StartsAtUtc = request.StartsAt?.UtcDateTime;
        item.EndsAtUtc = request.EndsAt?.UtcDateTime;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    private static DateTimeOffset? AsOffset(DateTime? value) => value is null ? null : new DateTimeOffset(DateTime.SpecifyKind(value.Value, DateTimeKind.Utc));

    public static async Task<bool> IsOpenAsync(AppDbContext db, string type, DateTime nowUtc, CancellationToken ct)
    {
        var window = await db.ApprovalApplicationWindows.AsNoTracking().SingleOrDefaultAsync(x => x.ApprovalType == type, ct);
        return window is null || ((!window.StartsAtUtc.HasValue || nowUtc >= window.StartsAtUtc.Value) &&
                                  (!window.EndsAtUtc.HasValue || nowUtc < window.EndsAtUtc.Value));
    }
}

public sealed record ApprovalApplicationWindowRequest(DateTimeOffset? StartsAt, DateTimeOffset? EndsAt);

[AttributeUsage(AttributeTargets.Method)]
public sealed class ApprovalWindowAttribute(string type) : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        // These endpoints also save drafts or perform review transitions.
        if (context.ActionArguments.TryGetValue("request", out var request) && request is CourseAdjustmentRequest adjustment && !adjustment.Submit ||
            context.ActionArguments.TryGetValue("input", out var input) && input is TransitionInput transition && transition.State != StudentDisciplineState.Submitted)
        {
            await next();
            return;
        }
        var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
        if (!await ApprovalApplicationWindowsController.IsOpenAsync(db, type, DateTime.UtcNow, context.HttpContext.RequestAborted))
        {
            context.Result = new ConflictObjectResult(new ProblemDetails { Status = 409, Title = SharedResourceText.Get("ApprovalApplicationWindows.Messages.WindowClosed"), Detail = SharedResourceText.Get("ApprovalApplicationWindows.Messages.WindowClosed") });
            return;
        }
        await next();
    }
}
