using Jiaowu.Api.Modules.Notifications.Contracts;
using Jiaowu.Api.Modules.Notifications.Application.Commands;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Route("api/portal-announcements")]
public sealed class PortalAnnouncementsController(AppDbContext db) : ControllerBase
{
    private const string Managers = SystemRoles.SuperAdmin + "," + SystemRoles.AcademicAdmin;
    private IQueryable<PortalAnnouncement> Visible()
    {
        var now = DateTime.UtcNow;
        return db.PortalAnnouncements.AsNoTracking().Where(x => x.IsPublished &&
            (x.StartsAt == null || x.StartsAt <= now) && (x.EndsAt == null || x.EndsAt > now));
    }

    [AllowAnonymous, HttpGet]
    public async Task<IActionResult> List(string? category, string? keyword, int page = 1, int pageSize = 10, CancellationToken ct = default)
    {
        var query = Visible();
        if (!string.IsNullOrWhiteSpace(category)) query = query.Where(x => x.Category == category);
        if (!string.IsNullOrWhiteSpace(keyword)) { var term = keyword.Trim(); query = query.Where(x => x.Title.Contains(term)); }
        page = Math.Clamp(page, 1, 10000); pageSize = Math.Clamp(pageSize, 1, 50);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.IsPinned).ThenByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new { x.Id, x.Title, x.Category, x.Publisher, x.IsPinned, x.CreatedAt }).ToListAsync(ct);
        return Ok(new { items, total });
    }
    [AllowAnonymous, HttpGet("{id:guid}")]
    public async Task<IActionResult> Detail(Guid id, CancellationToken ct) {
        var item = await Visible().Where(x => x.Id == id).Select(x => new { x.Id, x.Title, x.Content, x.IsRichText, x.Category, x.Publisher, x.CreatedAt }).SingleOrDefaultAsync(ct);
        return item is null ? NotFound() : Ok(item);
    }
    [Authorize(Roles = Managers), HttpGet("manage")]
    public async Task<IActionResult> Manage(int page = 1, CancellationToken ct = default) {
        page = Math.Clamp(page, 1, 10000);
        var query = db.PortalAnnouncements.AsNoTracking();
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.Id).Skip((page - 1) * 20).Take(20).ToListAsync(ct);
        return Ok(new { items, total });
    }

    private PortalAnnouncementsCommands Commands => new(db);

    private ActionResult Respond(AnnouncementChange result) => result switch
    {
        AnnouncementChange.Created(var id) => Ok(new { Id = id }),
        AnnouncementChange.Saved => NoContent(),
        AnnouncementChange.Missing => NotFound(),
        AnnouncementChange.Invalid error => ValidationProblem(error.Detail),
        _ => throw new InvalidOperationException()
    };

    [Authorize(Roles = Managers), HttpPost]
    public async Task<IActionResult> Create(PortalAnnouncementRequest request, CancellationToken ct) =>
        Respond(await Commands.CreateAsync(request, ct));

    [Authorize(Roles = Managers), HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, PortalAnnouncementRequest request, CancellationToken ct) =>
        Respond(await Commands.UpdateAsync(id, request, ct));
}
