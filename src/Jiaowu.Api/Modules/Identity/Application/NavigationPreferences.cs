using System.Text.Json;
using System.Text.RegularExpressions;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Identity.Contracts;

namespace Jiaowu.Api.Modules.Identity.Application;

internal static partial class NavigationPreferences
{
    public const int MaximumFavorites = 12;
    public const int CurrentSchemaVersion = 1;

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

    [GeneratedRegex("^[a-z0-9][a-z0-9.-]{0,79}$", RegexOptions.CultureInvariant)]
    internal static partial Regex MenuItemIdRegex();
}
