using Jiaowu.Api.Modules.Operations.Contracts;
using Jiaowu.Api.Modules.Operations.Application.Commands;
using Jiaowu.Api.Infrastructure.Localization;
using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Configuration;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Route("api/business-settings")]
public sealed class BusinessSettingsController(AppDbContext db, BusinessSettingsReader reader) : ControllerBase
{
    [HttpGet("approval-timeliness")]
    [Authorize(Roles = SystemRoles.SuperAdmin)]
    public async Task<IActionResult> GetApprovalTimeliness(CancellationToken ct) =>
        Ok(new { enabled = await db.SystemFeatureSettings.AsNoTracking().AnyAsync(x => x.Key == "ApprovalTimeliness" && x.IsEnabled, ct) });

    [HttpPut("approval-timeliness")]
    [Authorize(Roles = SystemRoles.SuperAdmin)]
    public async Task<IActionResult> PutApprovalTimeliness(ApprovalTimelinessRequest request, CancellationToken ct)
    {
        await new BusinessSettingsCommands(db, reader).SaveTimelinessAsync(request.Enabled, ct);
        return NoContent();
    }

    [HttpGet("branding")]
    [AllowAnonymous]
    public IActionResult Branding() => Ok(reader.Brand());

    [HttpGet("manifest.webmanifest")]
    [AllowAnonymous]
    public IActionResult Manifest()
    {
        var brand = reader.Brand();
        Response.Headers.CacheControl = "no-store";
        return new JsonResult(new {
            name = brand.ProductName, short_name = brand.ShortName, description = brand.Description,
            theme_color = "#152550", background_color = "#152550", display = "standalone", start_url = "/", scope = "/",
            icons = new[] { new { src = "/favicon.svg", sizes = "any", type = "image/svg+xml", purpose = "any maskable" } }
        }) { ContentType = "application/manifest+json" };
    }

    [HttpGet]
    [Authorize(Roles = SystemRoles.SuperAdmin)]
    public IActionResult Get() => Ok(reader.Read());

    [HttpPut]
    [Authorize(Roles = SystemRoles.SuperAdmin)]
    public async Task<IActionResult> Put(BusinessSettingsRequest request, CancellationToken ct)
    {
        var message = await new BusinessSettingsCommands(db, reader).SaveAsync(request, ct);
        return message is null ? NoContent() : BadRequest(new { message });
    }
}
