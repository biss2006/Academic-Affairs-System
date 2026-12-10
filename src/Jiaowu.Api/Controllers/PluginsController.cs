using Jiaowu.Api.Infrastructure.Localization;
using System.Security.Claims;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Plugins;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/plugins")]
public sealed class PluginsController(
    PluginRuntimeService runtime,
    PluginPackageService packages) : ControllerBase
{
    [HttpGet("runtime")]
    public async Task<ActionResult<IReadOnlyList<PluginRuntimeItem>>> GetRuntime(
        CancellationToken cancellationToken) =>
        Ok(await runtime.GetAllAsync(cancellationToken));

    [HttpGet]
    [Authorize(Policy = AppPermissions.PluginsManage)]
    public async Task<ActionResult<IReadOnlyList<PluginRuntimeItem>>> GetAll(
        CancellationToken cancellationToken) =>
        Ok(await runtime.GetAllAsync(cancellationToken));

    [HttpPut("{pluginId}/state")]
    [Authorize(Policy = AppPermissions.PluginsManage)]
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

    [HttpGet("packages")]
    [Authorize(Policy = AppPermissions.PluginsManage)]
    public async Task<ActionResult<IReadOnlyList<PluginPackageReleaseItem>>> GetPackages(
        CancellationToken cancellationToken) =>
        Ok(await packages.ListAsync(cancellationToken));

    [HttpPost("packages")]
    [Authorize(Policy = AppPermissions.PluginsManage)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(101 * 1024 * 1024)]
    public async Task<ActionResult<PluginPackageReleaseItem>> UploadPackage(
        [FromForm] PluginPackageUploadRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var package = await ReadAsync(request.Package, cancellationToken);
            var signature = await ReadAsync(request.Signature, cancellationToken);
            var result = await packages.StageAsync(
                package,
                signature,
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                cancellationToken);
            return CreatedAtAction(nameof(GetPackages), new { id = result.Id }, result);
        }
        catch (PluginPackageConflictException exception)
        {
            return Conflict(new ProblemDetails
            {
                Title = SharedResourceText.Get("Plugins.Messages.VersionConflict"),
                Detail = exception.Message,
                Status = StatusCodes.Status409Conflict
            });
        }
        catch (PluginPackageException exception)
        {
            return ValidationProblem(exception.Message);
        }
    }

    [HttpPost("packages/{id:guid}/activate")]
    [Authorize(Policy = AppPermissions.PluginsManage)]
    public async Task<ActionResult<PluginPackageReleaseItem>> ActivatePackage(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await packages.RequestActivationAsync(id, cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (PluginPackageException exception)
        {
            return ValidationProblem(exception.Message);
        }
    }

    [HttpDelete("packages/{id:guid}")]
    [Authorize(Policy = AppPermissions.PluginsManage)]
    public async Task<IActionResult> DeletePackage(
        Guid id,
        CancellationToken cancellationToken)
    {
        try
        {
            return await packages.DeleteStagedAsync(id, cancellationToken)
                ? NoContent()
                : NotFound();
        }
        catch (PluginPackageConflictException exception)
        {
            return Conflict(new ProblemDetails
            {
                Title = SharedResourceText.Get("Plugins.Messages.VersionCannotDelete"),
                Detail = exception.Message,
                Status = StatusCodes.Status409Conflict
            });
        }
    }

    private static async Task<byte[]> ReadAsync(
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (file.Length <= 0) throw new PluginPackageException("上传文件不能为空。");
        await using var input = file.OpenReadStream();
        await using var buffer = new MemoryStream(checked((int)file.Length));
        await input.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }
}

public sealed record UpdatePluginStateRequest(bool IsEnabled);

public sealed class PluginPackageUploadRequest
{
    public required IFormFile Package { get; init; }
    public required IFormFile Signature { get; init; }
}
