using Jiaowu.Api.Modules.Approvals.Application.Commands;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Roles = SystemRoles.SuperAdmin)]
[Route("api/approval-attachment-storage")]
public sealed class ApprovalAttachmentStorageController(AppDbContext db, IConfiguration configuration) : ControllerBase
{
    internal static Guid SettingId => ApprovalAttachmentStorageSetting.SettingId;
    private AttachmentStorageCommands Commands => new(db, configuration);

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var setting = await db.ApprovalAttachmentStorageSettings.AsNoTracking().SingleOrDefaultAsync(x => x.Id == SettingId, ct);
        return Ok(new { Provider = setting?.Provider ?? "Local", S3Configured = Commands.IsS3Configured() });
    }

    [HttpPut]
    public async Task<IActionResult> Put(StorageProviderRequest request, CancellationToken ct)
    {
        var message = await Commands.SaveAsync(request.Provider, ct);
        return message is null ? NoContent() : BadRequest(new { message });
    }
}

public sealed record StorageProviderRequest(string Provider);
