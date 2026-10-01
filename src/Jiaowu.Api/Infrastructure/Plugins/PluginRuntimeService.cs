using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Plugins;

public sealed record PluginRuntimeItem(
    string Id,
    string Name,
    string Description,
    string Version,
    string Category,
    bool IsEnabled,
    IReadOnlyList<string> NavigationPaths,
    IReadOnlyList<string> Capabilities,
    DateTime? StateChangedAt);

public sealed class PluginRuntimeService(
    AppDbContext db,
    BuiltInPluginCatalog catalog)
{
    public async Task<IReadOnlyList<PluginRuntimeItem>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        var installations = await db.PluginInstallations.AsNoTracking()
            .ToDictionaryAsync(x => x.PluginId, StringComparer.OrdinalIgnoreCase,
                cancellationToken);

        return catalog.All.Select(definition =>
        {
            installations.TryGetValue(definition.Id, out var installation);
            return ToRuntimeItem(definition, installation);
        }).ToArray();
    }

    public async Task<bool> IsEnabledAsync(
        string pluginId,
        CancellationToken cancellationToken = default)
    {
        if (catalog.Find(pluginId) is null) return false;
        var persisted = await db.PluginInstallations.AsNoTracking()
            .Where(x => x.PluginId == pluginId)
            .Select(x => (bool?)x.IsEnabled)
            .SingleOrDefaultAsync(cancellationToken);
        return persisted ?? true;
    }

    public async Task<PluginRuntimeItem?> SetEnabledAsync(
        string pluginId,
        bool isEnabled,
        string? changedByUserId,
        CancellationToken cancellationToken = default)
    {
        var definition = catalog.Find(pluginId);
        if (definition is null) return null;

        var installation = await db.PluginInstallations.SingleOrDefaultAsync(
            x => x.PluginId == definition.Id,
            cancellationToken);
        if (installation is null)
        {
            installation = new PluginInstallation
            {
                PluginId = definition.Id,
                InstalledVersion = definition.Version,
                IsEnabled = isEnabled,
                ChangedByUserId = changedByUserId
            };
            db.PluginInstallations.Add(installation);
        }
        else
        {
            installation.InstalledVersion = definition.Version;
            installation.IsEnabled = isEnabled;
            installation.ChangedByUserId = changedByUserId;
            installation.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
        return ToRuntimeItem(definition, installation);
    }

    private static PluginRuntimeItem ToRuntimeItem(
        BuiltInPluginDefinition definition,
        PluginInstallation? installation) =>
        new(
            definition.Id,
            definition.Name,
            definition.Description,
            definition.Version,
            definition.Category,
            installation?.IsEnabled ?? true,
            definition.NavigationPaths,
            definition.Capabilities,
            installation?.UpdatedAt);
}
