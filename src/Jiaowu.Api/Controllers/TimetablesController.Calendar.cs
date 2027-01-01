using Jiaowu.Api.Infrastructure.Localization;
using System.Security.Claims;
using System.Security.Cryptography;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Files;
using Jiaowu.Api.Infrastructure.Timetables;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jiaowu.Api.Modules.Timetables.Application.Commands;
using Jiaowu.Api.Modules.Timetables.Application.Queries;
using Jiaowu.Api.Modules.Timetables.Contracts;

namespace Jiaowu.Api.Controllers;

public sealed partial class TimetablesController
{
    private CalendarQueries Calendar => new(db, personalCalendarService);

    [HttpGet("mine/calendar-subscription")]
    [Authorize(Roles = SystemRoles.Student + "," + SystemRoles.Teacher)]
    public async Task<ActionResult> GetMyCalendarSubscription(
        CancellationToken cancellationToken)
    {
        var user = await CurrentUserAsync(cancellationToken);
        if (user is null) return Unauthorized();
        return Ok(BuildCalendarSubscriptionResponse(user));
    }

    [HttpPost("mine/calendar-subscription")]
    [Authorize(Roles = SystemRoles.Student + "," + SystemRoles.Teacher)]
    public async Task<ActionResult> EnableMyCalendarSubscription(
        CancellationToken cancellationToken)
    {
        var user = await CurrentUserAsync(cancellationToken);
        if (user is null) return Unauthorized();
        await new CalendarSubscriptions(db).EnableAsync(user, false, cancellationToken);
        return Ok(BuildCalendarSubscriptionResponse(user));
    }

    [HttpPost("mine/calendar-subscription/rotate")]
    [Authorize(Roles = SystemRoles.Student + "," + SystemRoles.Teacher)]
    public async Task<ActionResult> RotateMyCalendarSubscription(
        CancellationToken cancellationToken)
    {
        var user = await CurrentUserAsync(cancellationToken);
        if (user is null) return Unauthorized();
        await new CalendarSubscriptions(db).EnableAsync(user, true, cancellationToken);
        return Ok(BuildCalendarSubscriptionResponse(user));
    }

    [HttpDelete("mine/calendar-subscription")]
    [Authorize(Roles = SystemRoles.Student + "," + SystemRoles.Teacher)]
    public async Task<ActionResult> DisableMyCalendarSubscription(
        CancellationToken cancellationToken)
    {
        var user = await CurrentUserAsync(cancellationToken);
        if (user is null) return Unauthorized();
        await new CalendarSubscriptions(db).DisableAsync(user, cancellationToken);
        return NoContent();
    }

    [HttpGet("mine/calendar.ics")]
    [Authorize(Roles = SystemRoles.Student + "," + SystemRoles.Teacher)]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, "text/calendar; charset=utf-8")]
    public async Task<ActionResult> DownloadMyCalendar(
        CancellationToken cancellationToken)
    {
        var user = await CurrentUserAsync(cancellationToken);
        if (user is null) return Unauthorized();
        var result = await personalCalendarService.BuildAsync(user, cancellationToken);
        if (result is null) return CalendarProfileNotFound();
        return File(
            result.Content,
            "text/calendar; charset=utf-8",
            DownloadFileName.Export(SharedResourceText.Get("Exports.FileNames.TeachingCalendar"), ".ics", user.DisplayName));
    }

    [HttpGet("calendar/{userId:guid}/{accessToken}.ics")]
    [AllowAnonymous]
    [ProducesResponseType<FileContentResult>(StatusCodes.Status200OK, "text/calendar; charset=utf-8")]
    public async Task<ActionResult> GetCalendarFeed(
        Guid userId,
        string accessToken,
        CancellationToken cancellationToken)
    {
        var result = await Calendar.FeedAsync(userId, accessToken, cancellationToken);
        if (result is null) return NotFound();
        var etag = $"\"{Convert.ToHexString(SHA256.HashData(result.Content))}\"";
        if (Request.Headers.IfNoneMatch.ToString()
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(etag, StringComparer.Ordinal))
        {
            return StatusCode(StatusCodes.Status304NotModified);
        }
        Response.Headers.CacheControl = "private, max-age=300";
        Response.Headers.ETag = etag;
        Response.Headers.Append("X-Content-Type-Options", "nosniff");
        return File(result.Content, "text/calendar; charset=utf-8");
    }

    private async Task<ApplicationUser?> CurrentUserAsync(
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return null;
        return await Calendar.EnabledUserAsync(userId, cancellationToken);
    }

    private PersonalCalendarSubscriptionResponse BuildCalendarSubscriptionResponse(
        ApplicationUser user)
    {
        if (string.IsNullOrWhiteSpace(user.CalendarSubscriptionStamp))
            return new(false, null, null, null, null);

        var accessToken = personalCalendarService.CreateAccessToken(user);
        var feedPath =
            $"timetables/calendar/{user.Id:N}/{accessToken}.ics";
        var feedUrl =
            $"{Request.Scheme}://{Request.Host}{Request.PathBase}" +
            $"/api/{feedPath}";
        var webcalUrl = feedUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? $"webcal://{feedUrl[8..]}"
            : feedUrl.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                ? $"webcal://{feedUrl[7..]}"
                : feedUrl;
        return new(
            true,
            feedUrl,
            feedPath,
            webcalUrl,
            user.CalendarSubscriptionCreatedAt);
    }

    private ActionResult CalendarProfileNotFound() => Conflict(new ProblemDetails
    {
        Title = SharedResourceText.Get("Timetables.Messages.RecordNotLinked"),
        Detail = SharedResourceText.Get("Timetables.Messages.ActiveTeacherOrStudentNotLinked"),
        Status = StatusCodes.Status409Conflict
    });
}
