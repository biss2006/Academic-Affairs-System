using Jiaowu.Api.Modules.Notifications.Contracts;
using Jiaowu.Api.Modules.Notifications.Application.Commands;
using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using System.Net.Mail;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SuperAdmin)]
[Route("api/notification-settings")]
public sealed class NotificationSettingsController(AppDbContext db, NotificationSettings settings) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) => Ok(await settings.ReadAsync(ct));

    [HttpPut]
    public async Task<IActionResult> Put(NotificationSettingsRequest request, CancellationToken ct)
    {
        var message = await new NotificationSettingsCommands(db, settings).SaveAsync(request, ct);
        return message is null ? NoContent() : BadRequest(new { message });
    }
}
