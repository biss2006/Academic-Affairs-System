using Jiaowu.Api.Modules.Approvals.Application.Queries;
using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Jiaowu.Api.Modules.Approvals.Application.Commands;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SuperAdmin)]
[Route("api/approval-archive-settings")]
public sealed class ApprovalArchiveSettingsController(AppDbContext db) : ControllerBase
{
    public static readonly string[] Types = [.. ApprovalArchiveQueries.Types];

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) =>
        Ok(await ApprovalArchiveQueries.ListAsync(db, ct));

    [HttpPut("{type}")]
    public async Task<IActionResult> Put(string type, ApprovalArchiveSettingsRequest request, CancellationToken ct)
    {
        var result = await new ApprovalSettingsCommand(db).SaveArchiveAsync(type, request.Departments, ct);
        return result switch
        {
            ApprovalSettingResult.UnknownType => NotFound(),
            ApprovalSettingResult.Invalid error => BadRequest(new { message = error.Message }),
            ApprovalSettingResult.Saved => NoContent(),
            _ => throw new ArgumentOutOfRangeException(nameof(result))
        };
    }

    public static Task<string[]> ReadAsync(AppDbContext db, string type, CancellationToken ct) =>
        ApprovalArchiveQueries.ReadAsync(db, type, ct);
}

public sealed record ApprovalArchiveSettingsRequest([Required] List<string> Departments);
