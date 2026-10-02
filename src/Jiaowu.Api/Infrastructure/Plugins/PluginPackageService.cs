using System.Text.Json;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Plugins;

public sealed record PluginPackageReleaseItem(
    Guid Id,
    string PluginId,
    string Name,
    string Description,
    string Category,
    string Version,
    string PublisherId,
    string HostApiVersion,
    string Sha256,
    long PackageSize,
    PluginPackageStatus Status,
    DateTime CreatedAt,
    DateTime? ActivationRequestedAt,
    string? FailureMessage);

internal sealed record PluginActivationPointer(
    Guid ReleaseId,
    string PluginId,
    string Version,
    string Sha256,
    string PackagePath,
    string SignatureBase64);

public sealed class PluginPackageService(
    AppDbContext db,
    BuiltInPluginCatalog builtInCatalog,
    PluginPackageValidator validator,
    PluginPlatformOptions options,
    IHostEnvironment environment)
{
    public async Task<IReadOnlyList<PluginPackageReleaseItem>> ListAsync(
        CancellationToken cancellationToken = default) =>
        await db.PluginPackageReleases.AsNoTracking()
            .OrderBy(x => x.PluginId)
            .ThenByDescending(x => x.CreatedAt)
            .Select(x => ToItem(x))
            .ToArrayAsync(cancellationToken);

    public async Task<PluginPackageReleaseItem> StageAsync(
        byte[] package,
        byte[] signature,
        string? userId,
        CancellationToken cancellationToken = default)
    {
        var validated = validator.Validate(package, signature);
        if (builtInCatalog.Find(validated.Manifest.Id) is not null)
            throw new PluginPackageException("外部插件 ID 不能与内置插件重复。");
        if (await db.PluginPackageReleases.AnyAsync(x =>
                x.PluginId == validated.Manifest.Id &&
                x.Version == validated.Manifest.Version,
                cancellationToken))
        {
            throw new PluginPackageConflictException("同一插件版本已经上传。");
        }

        var release = new PluginPackageRelease
        {
            PluginId = validated.Manifest.Id,
            Name = validated.Manifest.Name.Trim(),
            Description = validated.Manifest.Description.Trim(),
            Category = validated.Manifest.Category.Trim(),
            Version = validated.Manifest.Version,
            PublisherId = validated.Manifest.PublisherId,
            HostApiVersion = validated.Manifest.HostApiVersion,
            Sha256 = validated.Sha256,
            ManifestJson = validated.ManifestJson,
            PackageContent = package,
            Signature = signature,
            Status = PluginPackageStatus.Staged,
            CreatedByUserId = userId
        };
        db.PluginPackageReleases.Add(release);
        await db.SaveChangesAsync(cancellationToken);
        return ToItem(release);
    }

    public async Task<PluginPackageReleaseItem?> RequestActivationAsync(
        Guid releaseId,
        CancellationToken cancellationToken = default)
    {
        var release = await db.PluginPackageReleases.SingleOrDefaultAsync(
            x => x.Id == releaseId,
            cancellationToken);
        if (release is null) return null;
        validator.Validate(release.PackageContent, release.Signature);

        var root = ResolveStorageRoot();
        var packageDirectory = Path.Combine(
            root,
            "packages",
            release.PluginId,
            release.Version);
        Directory.CreateDirectory(packageDirectory);
        var packagePath = Path.Combine(packageDirectory, $"{release.Sha256}.zip");
        await WriteAtomicallyAsync(packagePath, release.PackageContent, cancellationToken);

        var pointer = new PluginActivationPointer(
            release.Id,
            release.PluginId,
            release.Version,
            release.Sha256,
            Path.GetRelativePath(root, packagePath).Replace('\\', '/'),
            Convert.ToBase64String(release.Signature));
        var pointerDirectory = Path.Combine(root, "active");
        Directory.CreateDirectory(pointerDirectory);
        var pointerPath = Path.Combine(pointerDirectory, $"{release.PluginId}.json");
        var pointerBytes = JsonSerializer.SerializeToUtf8Bytes(pointer);
        await WriteAtomicallyAsync(pointerPath, pointerBytes, cancellationToken);

        var otherPending = await db.PluginPackageReleases
            .Where(x => x.PluginId == release.PluginId &&
                x.Id != release.Id &&
                x.Status == PluginPackageStatus.PendingActivation)
            .ToListAsync(cancellationToken);
        foreach (var item in otherPending)
            item.Status = PluginPackageStatus.Superseded;

        release.Status = PluginPackageStatus.PendingActivation;
        release.ActivationRequestedAt = DateTime.UtcNow;
        release.FailureMessage = null;
        release.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return ToItem(release);
    }

    public async Task<bool> DeleteStagedAsync(
        Guid releaseId,
        CancellationToken cancellationToken = default)
    {
        var release = await db.PluginPackageReleases.SingleOrDefaultAsync(
            x => x.Id == releaseId,
            cancellationToken);
        if (release is null) return false;
        if (release.Status is not (PluginPackageStatus.Staged or
            PluginPackageStatus.Superseded))
            throw new PluginPackageConflictException("只能删除暂存版本或已被替代的历史版本。");
        db.PluginPackageReleases.Remove(release);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    private string ResolveStorageRoot()
    {
        var root = Path.GetFullPath(options.StoragePath, environment.ContentRootPath);
        Directory.CreateDirectory(root);
        return root;
    }

    private static async Task WriteAtomicallyAsync(
        string path,
        byte[] content,
        CancellationToken cancellationToken)
    {
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        await File.WriteAllBytesAsync(temporary, content, cancellationToken);
        File.Move(temporary, path, overwrite: true);
    }

    internal static PluginPackageReleaseItem ToItem(PluginPackageRelease release) =>
        new(
            release.Id,
            release.PluginId,
            release.Name,
            release.Description,
            release.Category,
            release.Version,
            release.PublisherId,
            release.HostApiVersion,
            release.Sha256,
            release.PackageContent.LongLength,
            release.Status,
            release.CreatedAt,
            release.ActivationRequestedAt,
            release.FailureMessage);
}

public sealed class PluginPackageConflictException(string message) : Exception(message);
