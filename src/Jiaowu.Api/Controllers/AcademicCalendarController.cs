using Jiaowu.Api.Modules.AcademicCalendar.Application.Commands;
using Jiaowu.Api.Modules.AcademicCalendar.Contracts;
using System.Security.Claims;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.AcademicCalendar;
using Jiaowu.Api.Infrastructure.Localization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/academic-calendar")]
public sealed class AcademicCalendarController(
    AppDbContext db,
    HolidayCnClient holidayCnClient) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin;

    [HttpGet]
    public async Task<ActionResult> GetMyCalendar(Guid? academicTermId, CancellationToken cancellationToken)
    {
        var roles = User.FindAll(ClaimTypes.Role)
            .Select(claim => claim.Value)
            .ToHashSet(StringComparer.Ordinal);
        var events = db.AcademicCalendarEvents.AsNoTracking().Where(x => x.IsEnabled);
        if (academicTermId.HasValue)
            events = events.Where(x => x.AcademicTermId == academicTermId.Value);
        else
            events = events.Where(x => x.AcademicTerm!.IsCurrent);

        var items = await events
            .Include(x => x.AcademicTerm)
            .OrderBy(x => x.StartsOn)
            .ToListAsync(cancellationToken);

        return Ok(items.Where(item => IsForRoles(item.AudienceRoles, roles))
            .Select(ToResponse));
    }

    [HttpGet("manage")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> GetAll(Guid? academicTermId, CancellationToken cancellationToken)
    {
        var query = db.AcademicCalendarEvents.AsNoTracking().Include(x => x.AcademicTerm).AsQueryable();
        if (academicTermId.HasValue)
            query = query.Where(x => x.AcademicTermId == academicTermId.Value);
        return Ok((await query.OrderBy(x => x.StartsOn).ToListAsync(cancellationToken)).Select(ToResponse));
    }

    private CalendarCommands Commands => new(db, holidayCnClient);

    private ActionResult Respond(CalendarResult result) => result switch
    {
        CalendarResult.Created(var item) => CreatedAtAction(nameof(GetAll),
            new { academicTermId = item.AcademicTermId }, ToResponse(item)),
        CalendarResult.Updated(var item) => Ok(ToResponse(item)),
        CalendarResult.Deleted => NoContent(),
        CalendarResult.Missing => NotFound(),
        CalendarResult.Invalid error => ValidationProblem(error.Detail),
        CalendarResult.Unavailable => Problem(SharedResourceText.Get("AcademicCalendar.Holiday.SourceUnavailable"),
            StatusCodes.Status502BadGateway),
        CalendarResult.Synced summary => Ok(summary),
        _ => throw new InvalidOperationException()
    };

    [HttpPost]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Create(AcademicCalendarEventRequest request, CancellationToken cancellationToken) =>
        Respond(await Commands.CreateAsync(request, cancellationToken));

    [HttpPut("{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Update(Guid id, AcademicCalendarEventRequest request, CancellationToken cancellationToken) =>
        Respond(await Commands.UpdateAsync(id, request, cancellationToken));

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        Respond(await Commands.DeleteAsync(id, cancellationToken));

    [HttpGet("holidays/{year:int}")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> PreviewHolidays(int year, CancellationToken cancellationToken)
    {
        if (year is < 2000 or > 2100) return ValidationProblem(SharedResourceText.Get("AcademicCalendar.Year.Range"));
        try
        {
            var result = await holidayCnClient.GetYearAsync(year, cancellationToken);
            return Ok(new { result.Year, result.Papers, Days = result.Days.Select(day => new { day.Name, day.Date, day.IsOffDay }) });
        }
        catch (HttpRequestException)
        {
            return Problem(SharedResourceText.Get("AcademicCalendar.Holiday.SourceUnavailable"), statusCode: StatusCodes.Status502BadGateway);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Problem(SharedResourceText.Get("AcademicCalendar.Holiday.SourceUnavailable"), statusCode: StatusCodes.Status502BadGateway);
        }
        catch (InvalidOperationException exception)
        {
            return ValidationProblem(exception.Message);
        }
    }

    [HttpPut("holidays/sync")]
    [Authorize(Roles = Managers)]
    public async Task<ActionResult> SyncHolidays(HolidaySyncRequest request, CancellationToken cancellationToken) =>
        Respond(await Commands.SyncHolidaysAsync(request, cancellationToken));

    private ActionResult ValidationProblem(string detail) =>
        base.ValidationProblem(detail: detail);

    private ActionResult Problem(string detail, int statusCode) =>
        base.Problem(detail: detail, statusCode: statusCode);

    private static bool IsForRoles(string? audienceRoles, HashSet<string> roles) => string.IsNullOrWhiteSpace(audienceRoles) || audienceRoles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(roles.Contains);
    private static object ToResponse(AcademicCalendarEvent item) => new { item.Id, item.AcademicTermId, AcademicTermName = item.AcademicTerm?.Name, item.Title, item.Kind, item.StartsOn, item.EndsOn, item.ReminderDays, AudienceRoles = string.IsNullOrWhiteSpace(item.AudienceRoles) ? Array.Empty<string>() : item.AudienceRoles.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), item.Description, item.IsEnabled, item.Source, item.SourceYear, item.IsOffDay };
}
