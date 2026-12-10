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
        var address = request.EmailFromAddress?.Trim() ?? "";
        var name = request.EmailFromName?.Trim() ?? "";
        if (request.EmailEnabled && (!MailAddress.TryCreate(address, out _) || name.Length == 0 ||
            string.IsNullOrWhiteSpace(settings.Defaults.Email.Host) || settings.Defaults.Email.Port is < 1 or > 65535))
            return BadRequest(new { message = SharedResourceText.Get("NotificationSettings.Messages.SmtpSettingsRequired") });
        if (address.Length > 0 && !MailAddress.TryCreate(address, out _))
            return BadRequest(new { message = SharedResourceText.Get("NotificationSettings.Messages.InvalidSenderAddress") });
        var item = await db.NotificationSystemSettings.SingleOrDefaultAsync(x => x.Id == NotificationSettings.SettingId, ct);
        if (item is null) { item = settings.CreateDefault(); db.NotificationSystemSettings.Add(item); }
        item.EmailEnabled = request.EmailEnabled;
        item.EmailFromAddress = address;
        item.EmailFromName = name;
        item.MaxAttempts = request.MaxAttempts;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}

public sealed record NotificationSettingsRequest(bool EmailEnabled,
    [StringLength(320)] string? EmailFromAddress,
    [StringLength(100)] string? EmailFromName,
    [Range(1, 20)] int MaxAttempts);
