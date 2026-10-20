using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/account/navigation-preference")]
public sealed partial class NavigationPreferencesController(AppDbContext db) : ControllerBase
{
    public const int MaximumFavorites = 12;
    public const int CurrentSchemaVersion = 1;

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
                $"常用功能最多只能保存 {MaximumFavorites} 项。");
        }

        if (favorites.Any(x => !MenuItemIdRegex().IsMatch(x)))
        {
            ModelState.AddModelError(
                nameof(request.FavoriteItemIds),
                "菜单标识格式不正确。");
        }

        if (!ModelState.IsValid) return ValidationProblem(ModelState);

        var entity = await db.UserNavigationPreferences
            .SingleOrDefaultAsync(x => x.UserId == userId.Value, cancellationToken);
        var json = JsonSerializer.Serialize(new NavigationPreferenceConfiguration(favorites));
        if (entity is null)
        {
            entity = new UserNavigationPreference
            {
                UserId = userId.Value,
                SchemaVersion = CurrentSchemaVersion,
                ConfigurationJson = json
            };
            db.UserNavigationPreferences.Add(entity);
        }
        else
        {
            entity.SchemaVersion = CurrentSchemaVersion;
            entity.ConfigurationJson = json;
            entity.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
        return Ok(new NavigationPreferenceResponse(
            CurrentSchemaVersion,
            true,
            favorites));
    }

    [HttpDelete]
    public async Task<ActionResult<NavigationPreferenceResponse>> Reset(
        CancellationToken cancellationToken)
    {
        var userId = CurrentUserId();
        if (userId is null) return Unauthorized();

        var entity = await db.UserNavigationPreferences
            .SingleOrDefaultAsync(x => x.UserId == userId.Value, cancellationToken);
        if (entity is not null)
        {
            db.UserNavigationPreferences.Remove(entity);
            await db.SaveChangesAsync(cancellationToken);
        }

        return Ok(NavigationPreferenceResponse.Default);
    }

    internal static async Task<NavigationPreferenceResponse> ReadAsync(
        AppDbContext db,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var stored = await db.UserNavigationPreferences
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new { x.SchemaVersion, x.ConfigurationJson })
            .SingleOrDefaultAsync(cancellationToken);
        if (stored is null)
        {
            return NavigationPreferenceResponse.Default;
        }

        try
        {
            var configuration = JsonSerializer.Deserialize<NavigationPreferenceConfiguration>(
                stored.ConfigurationJson);
            var favorites = configuration?.FavoriteItemIds
                .Where(x => MenuItemIdRegex().IsMatch(x))
                .Distinct(StringComparer.Ordinal)
                .Take(MaximumFavorites)
                .ToArray() ?? [];
            return new NavigationPreferenceResponse(stored.SchemaVersion, true, favorites);
        }
        catch (JsonException)
        {
            return new NavigationPreferenceResponse(stored.SchemaVersion, true, []);
        }
    }

    private Guid? CurrentUserId()
    {
        var raw = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(raw, out var userId) ? userId : null;
    }

    [GeneratedRegex("^[a-z0-9][a-z0-9.-]{0,79}$", RegexOptions.CultureInvariant)]
    private static partial Regex MenuItemIdRegex();
}

public sealed record NavigationPreferenceUpdateRequest(
    [Required] IReadOnlyList<string> FavoriteItemIds);

public sealed record NavigationPreferenceResponse(
    int SchemaVersion,
    bool IsCustomized,
    IReadOnlyList<string> FavoriteItemIds)
{
    public static NavigationPreferenceResponse Default { get; } = new(1, false, []);
}

internal sealed record NavigationPreferenceConfiguration(
    IReadOnlyList<string> FavoriteItemIds);
