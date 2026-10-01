using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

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
    DateTime? StateChangedAt,
    string Source,
    string Status,
    bool RequiresRestart);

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

        var items = catalog.All.Select(definition =>
        {
            installations.TryGetValue(definition.Id, out var installation);
            return ToRuntimeItem(definition, installation);
        }).ToList();

        var packageReleases = await db.PluginPackageReleases.AsNoTracking()
            .Where(x => x.Status == PluginPackageStatus.Active ||
                x.Status == PluginPackageStatus.PendingActivation ||
                x.Status == PluginPackageStatus.Failed)
            .OrderByDescending(x => x.Status == PluginPackageStatus.PendingActivation)
            .ThenByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
        foreach (var release in packageReleases
                     .GroupBy(x => x.PluginId, StringComparer.OrdinalIgnoreCase)
                     .Select(x => x.First()))
        {
            installations.TryGetValue(release.PluginId, out var installation);
            items.Add(new PluginRuntimeItem(
                release.PluginId,
                release.Name,
                release.Description,
                release.Version,
                release.Category,
                installation?.IsEnabled ?? false,
                [],
                JsonSerializer.Deserialize<Jiaowu.Plugin.Abstractions.PluginManifest>(
                    release.ManifestJson)?.Capabilities ?? [],
                installation?.UpdatedAt ?? release.UpdatedAt,
                "package",
                release.Status.ToString(),
                release.Status == PluginPackageStatus.PendingActivation));
        }
        return items;
    }

    public async Task<bool> IsEnabledAsync(
        string pluginId,
        CancellationToken cancellationToken = default)
    {
        if (catalog.Find(pluginId) is null &&
            !await db.PluginPackageReleases.AsNoTracking().AnyAsync(x =>
                x.PluginId == pluginId && x.Status == PluginPackageStatus.Active,
                cancellationToken))
            return false;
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
        var package = definition is null
            ? await db.PluginPackageReleases.AsNoTracking()
                .Where(x => x.PluginId == pluginId &&
                    x.Status == PluginPackageStatus.Active)
                .OrderByDescending(x => x.CreatedAt)
                .FirstOrDefaultAsync(cancellationToken)
            : null;
        if (definition is null && package is null) return null;
        var canonicalId = definition?.Id ?? package!.PluginId;
        var version = definition?.Version ?? package!.Version;

        var installation = await db.PluginInstallations.SingleOrDefaultAsync(
            x => x.PluginId == canonicalId,
            cancellationToken);
        if (installation is null)
        {
            installation = new PluginInstallation
            {
                PluginId = canonicalId,
                InstalledVersion = version,
                IsEnabled = isEnabled,
                ChangedByUserId = changedByUserId
            };
            db.PluginInstallations.Add(installation);
        }
        else
        {
            installation.InstalledVersion = version;
            installation.IsEnabled = isEnabled;
            installation.ChangedByUserId = changedByUserId;
            installation.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
        if (definition is not null) return ToRuntimeItem(definition, installation);
        var manifest = JsonSerializer.Deserialize<Jiaowu.Plugin.Abstractions.PluginManifest>(
            package!.ManifestJson);
        return new PluginRuntimeItem(
            package.PluginId,
            package.Name,
            package.Description,
            package.Version,
            package.Category,
            installation.IsEnabled,
            [],
            manifest?.Capabilities ?? [],
            installation.UpdatedAt,
            "package",
            package.Status.ToString(),
            false);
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
            installation?.UpdatedAt,
            "built-in",
            "Active",
            false);
}
