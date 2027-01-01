using Jiaowu.Api.Infrastructure.Localization;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using MySql.Data.MySqlClient;

namespace Jiaowu.Api.Infrastructure.Operations;

public sealed partial class DatabaseBackupService
{
    private async Task CreateSqliteBackupAsync(
        string backupPath,
        CancellationToken cancellationToken)
    {
        var sourceBuilder = new SqliteConnectionStringBuilder(
            configuration.GetConnectionString("SQLite")
            ?? throw new InvalidOperationException("缺少 ConnectionStrings:SQLite。"));
        if (!Path.IsPathRooted(sourceBuilder.DataSource))
        {
            sourceBuilder.DataSource = Path.GetFullPath(
                sourceBuilder.DataSource,
                environment.ContentRootPath);
        }

        var destinationBuilder = new SqliteConnectionStringBuilder
        {
            DataSource = backupPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        };
        await using var source = new SqliteConnection(sourceBuilder.ConnectionString);
        await using var destination = new SqliteConnection(destinationBuilder.ConnectionString);
        await source.OpenAsync(cancellationToken);
        await destination.OpenAsync(cancellationToken);
        source.BackupDatabase(destination);
    }

    private static async Task<int> DrillSqliteAsync(
        string backupPath,
        CancellationToken cancellationToken)
    {
        var drillPath = Path.Combine(
            Path.GetDirectoryName(backupPath)!,
            $".restore-drill-{Guid.NewGuid():N}.sqlite");
        try
        {
            var sourceBuilder = new SqliteConnectionStringBuilder
            {
                DataSource = backupPath,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            };
            var drillBuilder = new SqliteConnectionStringBuilder
            {
                DataSource = drillPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false
            };
            await using var source = new SqliteConnection(sourceBuilder.ConnectionString);
            await using var drill = new SqliteConnection(drillBuilder.ConnectionString);
            await source.OpenAsync(cancellationToken);
            await drill.OpenAsync(cancellationToken);
            source.BackupDatabase(drill);

            await using var integrity = drill.CreateCommand();
            integrity.CommandText = "PRAGMA integrity_check;";
            var integrityResult = Convert.ToString(
                await integrity.ExecuteScalarAsync(cancellationToken));
            if (!string.Equals(integrityResult, "ok", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"SQLite 完整性检查返回 {integrityResult ?? "空结果"}。");

            await using var tables = drill.CreateCommand();
            tables.CommandText =
                "SELECT COUNT(*) FROM sqlite_master " +
                "WHERE type = 'table' AND name NOT LIKE 'sqlite_%';";
            return Convert.ToInt32(await tables.ExecuteScalarAsync(cancellationToken));
        }
        finally
        {
            if (File.Exists(drillPath))
                File.Delete(drillPath);
            if (File.Exists($"{drillPath}-shm"))
                File.Delete($"{drillPath}-shm");
            if (File.Exists($"{drillPath}-wal"))
                File.Delete($"{drillPath}-wal");
        }
    }
}
