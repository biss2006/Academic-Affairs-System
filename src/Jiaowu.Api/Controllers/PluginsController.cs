using System.Security.Claims;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Plugins;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/plugins")]
public sealed class PluginsController(PluginRuntimeService runtime) : ControllerBase
{
    [HttpGet("runtime")]
    public async Task<ActionResult<IReadOnlyList<PluginRuntimeItem>>> GetRuntime(
        CancellationToken cancellationToken) =>
        Ok(await runtime.GetAllAsync(cancellationToken));

    [HttpGet]
    [Authorize(Roles = SystemRoles.SuperAdmin)]
    public async Task<ActionResult<IReadOnlyList<PluginRuntimeItem>>> GetAll(
        CancellationToken cancellationToken) =>
        Ok(await runtime.GetAllAsync(cancellationToken));

    [HttpPut("{pluginId}/state")]
    [Authorize(Roles = SystemRoles.SuperAdmin)]
    public async Task<ActionResult<PluginRuntimeItem>> SetState(
        string pluginId,
        UpdatePluginStateRequest request,
        CancellationToken cancellationToken)
    {
        var result = await runtime.SetEnabledAsync(
            pluginId,
            request.IsEnabled,
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }
}

public sealed record UpdatePluginStateRequest(bool IsEnabled);
