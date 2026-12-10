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
        var setting = await db.SystemFeatureSettings.SingleOrDefaultAsync(x => x.Key == "ApprovalTimeliness", ct);
        if (setting is null) { setting = new SystemFeatureSetting { Key = "ApprovalTimeliness" }; db.SystemFeatureSettings.Add(setting); }
        setting.IsEnabled = request.Enabled;
        setting.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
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
        var fields = new[] { request.BrandName, request.InstitutionName, request.ProductName, request.ShortName, request.Tagline, request.Description, request.IssuingOffice, request.DocumentNumberPrefix };
        if (fields.Any(string.IsNullOrWhiteSpace)) return BadRequest(new { message = SharedResourceText.Get("BusinessSettings.Messages.AllSettingsRequired") });
        var item = await db.BusinessSettings.SingleOrDefaultAsync(x => x.Id == BusinessSettingsReader.SettingId, ct);
        if (item is null) { item = reader.Defaults(); db.BusinessSettings.Add(item); }
        item.BrandName = request.BrandName.Trim(); item.InstitutionName = request.InstitutionName.Trim(); item.ProductName = request.ProductName.Trim();
        item.ShortName = request.ShortName.Trim(); item.Tagline = request.Tagline.Trim(); item.Description = request.Description.Trim();
        item.IssuingOffice = request.IssuingOffice.Trim(); item.DocumentNumberPrefix = request.DocumentNumberPrefix.Trim(); item.GradeAppealWindowDays = request.GradeAppealWindowDays;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}

public sealed record BusinessSettingsRequest(
    [Required, StringLength(100)] string BrandName,
    [Required, StringLength(100)] string InstitutionName,
    [Required, StringLength(200)] string ProductName,
    [Required, StringLength(100)] string ShortName,
    [Required, StringLength(200)] string Tagline,
    [Required, StringLength(500)] string Description,
    [Required, StringLength(100)] string IssuingOffice,
    [Required, StringLength(32)] string DocumentNumberPrefix,
    [Range(1, 180)] int GradeAppealWindowDays);

public sealed record ApprovalTimelinessRequest(bool Enabled);
