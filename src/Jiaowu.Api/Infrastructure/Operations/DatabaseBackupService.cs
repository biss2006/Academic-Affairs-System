using Jiaowu.Api.Infrastructure.Localization;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using MySql.Data.MySqlClient;

namespace Jiaowu.Api.Infrastructure.Operations;

public sealed record BackupArtifact(
    string Id,
    string FileName,
    string Provider,
    DateTime CreatedAt,
    long SizeBytes,
    string Sha256,
    string? Note,
    DateTime? LastDrillAt,
    bool? LastDrillSucceeded,
    string? LastDrillDetail,
    long? LastDrillDurationMilliseconds);

public sealed record RestoreDrillResult(
    string BackupId,
    bool Succeeded,
    DateTime CompletedAt,
    string Detail,
    long DurationMilliseconds,
    int? TableCount);

public sealed partial class DatabaseBackupService(
    DatabaseOptions databaseOptions,
    OperationsOptions options,
    IConfiguration configuration,
    IHostEnvironment environment,
    ILogger<DatabaseBackupService> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    private readonly SemaphoreSlim operationLock = new(1, 1);
    private readonly string backupDirectory = ResolveBackupDirectory(
        options.BackupDirectory,
        environment.ContentRootPath);

    public async Task<IReadOnlyCollection<BackupArtifact>> ListAsync(
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(backupDirectory);
        var items = new List<BackupArtifact>();
        foreach (var metadataPath in Directory.EnumerateFiles(
                     backupDirectory,
                     "*.metadata.json",
                     SearchOption.TopDirectoryOnly))
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await using var stream = File.OpenRead(metadataPath);
                var artifact = await JsonSerializer.DeserializeAsync<BackupArtifact>(
                    stream,
                    JsonOptions,
                    cancellationToken);
                if (artifact is not null &&
                    File.Exists(Path.Combine(backupDirectory, artifact.FileName)))
                {
                    items.Add(artifact);
                }
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException or JsonException)
            {
                logger.LogWarning(
                    exception,
                    "Unable to read backup metadata {MetadataFile}.",
                    Path.GetFileName(metadataPath));
            }
        }

        return items
            .OrderByDescending(x => x.CreatedAt)
            .ToArray();
    }

    public async Task<BackupArtifact> CreateAsync(
        string? note,
        CancellationToken cancellationToken)
    {
        await operationLock.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(backupDirectory);
            var createdAt = DateTime.UtcNow;
            var id = $"{createdAt:yyyyMMddHHmmss}-{Guid.NewGuid():N}"[..29];
            var provider = NormalizeProvider(databaseOptions.Provider);
            var extension = provider == "SQLite" ? ".sqlite" : ".sql";
            var fileName = $"jiaowu-{id}{extension}";
            var backupPath = Path.Combine(backupDirectory, fileName);

            try
            {
                if (provider == "SQLite")
                    await CreateSqliteBackupAsync(backupPath, cancellationToken);
                else
                    await CreateMySqlBackupAsync(backupPath, cancellationToken);

                var fileInfo = new FileInfo(backupPath);
                var artifact = new BackupArtifact(
                    id,
                    fileName,
                    provider,
                    createdAt,
                    fileInfo.Length,
                    await ComputeHashAsync(backupPath, cancellationToken),
                    NormalizeNote(note),
                    null,
                    null,
                    null,
                    null);
                await WriteMetadataAsync(artifact, cancellationToken);
                return artifact;
            }
            catch
            {
                if (File.Exists(backupPath))
                    File.Delete(backupPath);
                throw;
            }
        }
        finally
        {
            operationLock.Release();
        }
    }

    public async Task<RestoreDrillResult> RunRestoreDrillAsync(
        string backupId,
        CancellationToken cancellationToken)
    {
        await operationLock.WaitAsync(cancellationToken);
        try
        {
            var artifact = (await ListAsync(cancellationToken))
                .SingleOrDefault(x => x.Id.Equals(backupId, StringComparison.Ordinal));
            if (artifact is null)
                throw new FileNotFoundException("未找到指定备份。");

            var backupPath = Path.Combine(backupDirectory, artifact.FileName);
            var actualHash = await ComputeHashAsync(backupPath, cancellationToken);
            if (!CryptographicOperations.FixedTimeEquals(
                    Convert.FromHexString(artifact.Sha256),
                    Convert.FromHexString(actualHash)))
            {
                var damaged = await CompleteDrillAsync(
                    artifact,
                    false,
                    "备份文件校验和不一致，恢复演练已中止。",
                    0,
                    null,
                    cancellationToken);
                return damaged;
            }

            var stopwatch = Stopwatch.StartNew();
            RestoreDrillResult result;
            try
            {
                var tableCount = artifact.Provider == "SQLite"
                    ? await DrillSqliteAsync(backupPath, cancellationToken)
                    : await DrillMySqlAsync(backupPath, cancellationToken);
                stopwatch.Stop();
                result = await CompleteDrillAsync(
                    artifact,
                    true,
                    $"已在隔离数据库完成恢复并通过完整性检查，共发现 {tableCount} 张业务表。",
                    stopwatch.ElapsedMilliseconds,
                    tableCount,
                    cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                stopwatch.Stop();
                logger.LogError(
                    exception,
                    "Restore drill failed for backup {BackupId}.",
                    artifact.Id);
                result = await CompleteDrillAsync(
                    artifact,
                    false,
                    $"恢复演练失败：{SafeMessage(exception)}",
                    stopwatch.ElapsedMilliseconds,
                    null,
                    cancellationToken);
            }

            return result;
        }
        finally
        {
            operationLock.Release();
        }
    }

    private async Task<RestoreDrillResult> CompleteDrillAsync(
        BackupArtifact artifact,
        bool succeeded,
        string detail,
        long durationMilliseconds,
        int? tableCount,
        CancellationToken cancellationToken)
    {
        var completedAt = DateTime.UtcNow;
        var updated = artifact with
        {
            LastDrillAt = completedAt,
            LastDrillSucceeded = succeeded,
            LastDrillDetail = detail,
            LastDrillDurationMilliseconds = durationMilliseconds
        };
        await WriteMetadataAsync(updated, cancellationToken);
        return new RestoreDrillResult(
            artifact.Id,
            succeeded,
            completedAt,
            detail,
            durationMilliseconds,
            tableCount);
    }

    private async Task WriteMetadataAsync(
        BackupArtifact artifact,
        CancellationToken cancellationToken)
    {
        var metadataPath = Path.Combine(
            backupDirectory,
            $"{artifact.Id}.metadata.json");
        var temporaryPath = $"{metadataPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = new FileStream(
                             temporaryPath,
                             FileMode.CreateNew,
                             FileAccess.Write,
                             FileShare.None,
                             16384,
                             FileOptions.Asynchronous))
            {
                await JsonSerializer.SerializeAsync(
                    stream,
                    artifact,
                    JsonOptions,
                    cancellationToken);
            }
            File.Move(temporaryPath, metadataPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static async Task<string> ComputeHashAsync(
        string path,
        CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(
            await SHA256.HashDataAsync(stream, cancellationToken));
    }

    private static string ResolveBackupDirectory(
        string configuredPath,
        string contentRoot)
    {
        if (string.IsNullOrWhiteSpace(configuredPath))
            throw new InvalidOperationException("Operations:BackupDirectory 不能为空。");
        return Path.IsPathRooted(configuredPath)
            ? Path.GetFullPath(configuredPath)
            : Path.GetFullPath(configuredPath, contentRoot);
    }

    private static string NormalizeProvider(string provider) =>
        provider.Equals("SQLite", StringComparison.OrdinalIgnoreCase)
            ? "SQLite"
            : provider.Equals("MySql", StringComparison.OrdinalIgnoreCase)
                ? "MySql"
                : throw new InvalidOperationException($"不支持数据库 Provider '{provider}'。");

    private static string? NormalizeNote(string? note)
    {
        if (string.IsNullOrWhiteSpace(note)) return null;
        var trimmed = note.Trim();
        return trimmed.Length <= 200 ? trimmed : trimmed[..200];
    }

    private static string SafeMessage(Exception exception)
    {
        var message = exception.GetBaseException().Message;
        return message.Length <= 500 ? message : message[..500];
    }

    private static string TrimToolError(string error)
    {
        var trimmed = error.Trim();
        if (trimmed.Length == 0) return SharedResourceText.Get("Operations.Backup.NoErrorDetails");
        return trimmed.Length <= 500 ? trimmed : trimmed[..500];
    }
}
