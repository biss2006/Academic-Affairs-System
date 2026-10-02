using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Plugin.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Plugins;

public sealed class PluginMigrationRunner(
    AppDbContext db,
    IEnumerable<IPluginDatabaseMigration> migrations,
    ILogger<PluginMigrationRunner> logger)
{
    public async Task ApplyAsync(CancellationToken cancellationToken = default)
    {
        var provider = db.Database.IsSqlite()
            ? PluginDatabaseProvider.Sqlite
            : PluginDatabaseProvider.MySql;
        foreach (var migration in migrations
                     .OrderBy(x => x.PluginId, StringComparer.Ordinal)
                     .ThenBy(x => x.MigrationId, StringComparer.Ordinal))
        {
            if (await db.PluginMigrationHistory.AsNoTracking().AnyAsync(x =>
                    x.PluginId == migration.PluginId &&
                    x.MigrationId == migration.MigrationId,
                    cancellationToken))
                continue;

            await using var transaction = await db.Database.BeginTransactionAsync(
                cancellationToken);
            foreach (var statement in migration.GetStatements(provider))
            {
                if (string.IsNullOrWhiteSpace(statement)) continue;
                await db.Database.ExecuteSqlRawAsync(statement, cancellationToken);
            }
            db.PluginMigrationHistory.Add(new PluginMigrationHistory
            {
                PluginId = migration.PluginId,
                MigrationId = migration.MigrationId,
                AppliedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            logger.LogInformation(
                "已应用插件 {PluginId} 迁移 {MigrationId}",
                migration.PluginId,
                migration.MigrationId);
        }
    }
}
