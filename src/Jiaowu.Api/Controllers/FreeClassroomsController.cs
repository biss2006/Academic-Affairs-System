using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Timetables;
using Jiaowu.Api.Modules.Timetables.Application.Queries;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Route("api/timetables")]
public sealed class FreeClassroomsController(
    AppDbContext db,
    ClassroomReservationAvailabilityService reservationAvailability) : ControllerBase
{
    private FreeClassroomQueries Queries => new(db, reservationAvailability);

    [HttpGet("free-classrooms/options")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> GetOptions(
        Guid? academicTermId,
        CancellationToken cancellationToken) =>
        Ok(await Queries.GetOptions(academicTermId, cancellationToken));

    [HttpGet("free-classrooms")]
    [Authorize(Roles = SystemRoles.Student)]
    public async Task<ActionResult> Get(
        Guid academicTermId,
        [Range(1, 30)] int week,
        [Range(1, 7)] int dayOfWeek,
        [Range(1, 30)] int startPeriod,
        [Range(1, 6)] int periodCount = 1,
        Guid? campusId = null,
        Guid? buildingId = null,
        [Range(0, 10000)] int? minimumCapacity = null,
        CancellationToken cancellationToken = default)
    {
        var result = await Queries.Get(academicTermId, week, dayOfWeek, startPeriod, periodCount,
            campusId, buildingId, minimumCapacity, cancellationToken);
        return result.Status switch
        {
            VacancyStatus.Available => Ok(result.Value),
            VacancyStatus.MissingTerm => NotFound(),
            VacancyStatus.Unpublished => Conflict(new ProblemDetails
            {
                Title = SharedResourceText.Get("TimetableManagement.Messages.TimetableNotPublishedTitle"),
                Detail = SharedResourceText.Get("TimetableManagement.Messages.TimetableNotPublished"),
                Status = StatusCodes.Status409Conflict
            }),
            VacancyStatus.InvalidPeriod => ValidationProblem(SharedResourceText.Get("TimetableManagement.Messages.PeriodUnavailable")),
            VacancyStatus.OutsideTerm => ValidationProblem(SharedResourceText.Get("TimetableManagement.Messages.DateOutsideTerm")),
            _ => throw new InvalidOperationException()
        };
    }
}
