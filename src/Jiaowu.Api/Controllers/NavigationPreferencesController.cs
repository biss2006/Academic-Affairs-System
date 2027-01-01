using Jiaowu.Api.Modules.Identity.Contracts;
using Jiaowu.Api.Modules.Identity.Application.Commands;
using Jiaowu.Api.Infrastructure.Localization;
using static Jiaowu.Api.Modules.Identity.Application.NavigationPreferences;
using System.Security.Claims;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/account/navigation-preference")]
public sealed class NavigationPreferencesController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<NavigationPreferenceResponse>> Get(
        CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        if (userId is null) return Unauthorized();

        return Ok(await ReadAsync(db, userId.Value, cancellationToken));
    }

    [HttpPut]
    public async Task<ActionResult<NavigationPreferenceResponse>> Put(
        NavigationPreferenceUpdateRequest request,
        CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        if (userId is null) return Unauthorized();

        var favorites = request.FavoriteItemIds
            .Select(x => x.Trim())
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (favorites.Length > MaximumFavorites)
        {
            ModelState.AddModelError(
                nameof(request.FavoriteItemIds),
                SharedResourceText.Get("NavigationPreferences.FavoriteLimit", MaximumFavorites));
        }

        if (favorites.Any(x => !MenuItemIdRegex().IsMatch(x)))
        {
            ModelState.AddModelError(
                nameof(request.FavoriteItemIds),
                SharedResourceText.Get("NavigationPreferences.InvalidMenuId"));
        }

        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        return Ok(await new NavigationPreferenceCommands(db).SaveAsync(userId.Value, favorites, cancellationToken));
    }

    [HttpDelete]
    public async Task<ActionResult<NavigationPreferenceResponse>> Reset(
        CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        if (userId is null) return Unauthorized();
        await new NavigationPreferenceCommands(db).ResetAsync(userId.Value, cancellationToken);
        return Ok(NavigationPreferenceResponse.Default);
    }

    private Guid? CurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var userId) ? userId : null;
    }
}
