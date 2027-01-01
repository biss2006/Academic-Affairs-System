using System.Text.Json;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Jiaowu.Api.Modules.Identity.Contracts;
using static Jiaowu.Api.Modules.Identity.Application.NavigationPreferences;

namespace Jiaowu.Api.Modules.Identity.Application.Commands;

internal sealed class NavigationPreferenceCommands(AppDbContext db)
{
    public async Task<NavigationPreferenceResponse> SaveAsync(
        Guid userId, string[] favorites, CancellationToken cancellationToken)
    {
        var entity = await db.UserNavigationPreferences
            .SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);
        var json = JsonSerializer.Serialize(new NavigationPreferenceConfiguration(favorites));
        if (entity is null)
        {
            entity = new UserNavigationPreference
            {
                UserId = userId,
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
        return new NavigationPreferenceResponse(
            CurrentSchemaVersion,
            true,
            favorites);
    }

    public async Task ResetAsync(Guid userId, CancellationToken cancellationToken)
    {
        var entity = await db.UserNavigationPreferences
            .SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);
        if (entity is not null)
        {
            db.UserNavigationPreferences.Remove(entity);
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
