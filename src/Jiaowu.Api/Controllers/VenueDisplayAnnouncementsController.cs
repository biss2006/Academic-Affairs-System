using Jiaowu.Api.Modules.Notifications.Contracts;
using Jiaowu.Api.Modules.Notifications.Application.Commands;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin)]
[Route("api/venue-display-announcements")]
public sealed class VenueDisplayAnnouncementsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> Get(CancellationToken cancellationToken) => Ok(await db.VenueDisplayAnnouncements.AsNoTracking()
        .OrderByDescending(x => x.IsPinned).ThenByDescending(x => x.IsUrgent).ThenByDescending(x => x.Priority).ThenByDescending(x => x.UpdatedAt)
        .Select(x => new { x.Id, x.Title, x.Content, x.Scope, x.TargetId, x.IsPublished, x.IsPinned, x.IsUrgent, x.Priority, x.StartsAt, x.EndsAt, x.UpdatedAt })
        .ToListAsync(cancellationToken));

    [HttpGet("options")]
    public async Task<ActionResult> Options(CancellationToken cancellationToken) => Ok(new
    {
        Campuses = await db.Campuses.AsNoTracking().Where(x => x.IsEnabled).OrderBy(x => x.Name).Select(x => new { x.Id, x.Name }).ToListAsync(cancellationToken),
        Buildings = await db.Buildings.AsNoTracking().Where(x => x.IsEnabled).OrderBy(x => x.Name).Select(x => new { x.Id, x.Name, x.CampusId }).ToListAsync(cancellationToken),
        Classrooms = await db.Classrooms.AsNoTracking().Where(x => x.IsEnabled).OrderBy(x => x.Building!.Name).ThenBy(x => x.Code).Select(x => new { x.Id, x.Name, x.BuildingId, BuildingName = x.Building!.Name }).ToListAsync(cancellationToken)
    });

    private VenueDisplayAnnouncementsCommands Commands => new(db);

    private ActionResult Respond(AnnouncementChange result) => result switch
    {
        AnnouncementChange.Created(var id) => CreatedAtAction(nameof(Get), new { Id = id }, new { Id = id }),
        AnnouncementChange.Saved => NoContent(),
        AnnouncementChange.Missing => NotFound(),
        AnnouncementChange.Invalid error => ValidationProblem(error.Detail),
        _ => throw new InvalidOperationException()
    };

    [HttpPost]
    public async Task<ActionResult> Create(UpsertVenueDisplayAnnouncementRequest request, CancellationToken cancellationToken) =>
        Respond(await Commands.CreateAsync(request, cancellationToken));

    [HttpPut("{id:guid}")]
    public async Task<ActionResult> Update(Guid id, UpsertVenueDisplayAnnouncementRequest request, CancellationToken cancellationToken) =>
        Respond(await Commands.UpdateAsync(id, request, cancellationToken));

    [HttpDelete("{id:guid}")]
    public async Task<ActionResult> Delete(Guid id, CancellationToken cancellationToken) =>
        Respond(await Commands.DeleteAsync(id, cancellationToken));
}
