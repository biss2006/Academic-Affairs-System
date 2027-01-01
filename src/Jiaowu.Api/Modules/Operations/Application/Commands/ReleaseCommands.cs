using Jiaowu.Api.Infrastructure.Localization;
using System.Data;
using System.IO.Compression;
using System.Security.Cryptography;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Operations.Application.Commands;

internal enum ReleaseDeletion { Missing, Published, Deleted }

internal sealed class ReleaseCommands(AppDbContext db)
{
    private const long MaximumExpandedBytes = 150 * 1024 * 1024;
    private const int MaximumZipEntries = 10_000;

    public async Task<(AppUpdateRelease? Release, string? ArchiveError)> UploadAsync(
        AppUpdatePlatform platform, AppUpdateChannel channel, string version, string nativeVersion,
        string? notes, IFormFile bundle, string actor, CancellationToken cancellationToken)
    {
        var exists = await db.AppUpdateReleases.AsNoTracking()
            .AnyAsync(
                x =>
                    x.Platform == platform &&
                    x.Channel == channel &&
                    x.NativeVersion == nativeVersion &&
                    x.Version == version,
                cancellationToken);
        if (exists) return (null, null);

        await using var source = bundle.OpenReadStream();
        await using var buffer = new MemoryStream(
            checked((int)bundle.Length));
        await source.CopyToAsync(buffer, cancellationToken);
        var content = buffer.ToArray();
        var archiveError = ValidateArchive(content);
        if (archiveError is not null) return (null, archiveError);

        var fileName = Path.GetFileName(bundle.FileName.Trim());
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > 180)
            fileName = $"jiaowu-web-{version}.zip";

        var release = new AppUpdateRelease
        {
            Platform = platform,
            Channel = channel,
            Version = version,
            NativeVersion = nativeVersion,
            ReleaseNotes = NullIfWhiteSpace(notes),
            FileName = fileName,
            FileSize = content.LongLength,
            Sha256 = Convert.ToHexString(
                    SHA256.HashData(content))
                .ToLowerInvariant(),
            BundleContent = content,
            CreatedByUserName = actor
        };
        db.AppUpdateReleases.Add(release);
        await db.SaveChangesAsync(cancellationToken);
        return (release, null);
    }

    public async Task<AppUpdateRelease?> PublishAsync(Guid id, string actor, CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        var published = await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);
            var target = await db.AppUpdateReleases
                .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
            if (target is null) return null;

            var currentlyPublished = await db.AppUpdateReleases
                .Where(x =>
                    x.Id != target.Id &&
                    x.Platform == target.Platform &&
                    x.Channel == target.Channel &&
                    x.NativeVersion == target.NativeVersion &&
                    x.Status == AppUpdateReleaseStatus.Published)
                .ToListAsync(cancellationToken);
            foreach (var release in currentlyPublished)
                release.Status = AppUpdateReleaseStatus.Archived;

            target.Status = AppUpdateReleaseStatus.Published;
            target.PublishedAt = DateTime.UtcNow;
            target.PublishedByUserName = actor;
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return target;
        });
        return published;
    }

    public async Task<ReleaseDeletion> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var release = await db.AppUpdateReleases
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
        if (release is null) return ReleaseDeletion.Missing;
        if (release.Status == AppUpdateReleaseStatus.Published)
            return ReleaseDeletion.Published;

        db.AppUpdateReleases.Remove(release);
        await db.SaveChangesAsync(cancellationToken);
        return ReleaseDeletion.Deleted;
    }

    private static string? ValidateArchive(byte[] content)
    {
        try
        {
            using var stream = new MemoryStream(content, writable: false);
            using var archive = new ZipArchive(
                stream,
                ZipArchiveMode.Read,
                leaveOpen: false);
            if (archive.Entries.Count is 0 or > MaximumZipEntries)
                return SharedResourceText.Get("AppUpdates.Archive.EntryCount", MaximumZipEntries);

            long expandedBytes = 0;
            var hasRootIndex = false;
            foreach (var entry in archive.Entries)
            {
                var normalized = entry.FullName.Replace('\\', '/');
                if (normalized.StartsWith('/') ||
                    normalized.Split('/').Any(part => part == ".."))
                {
                    return SharedResourceText.Get("AppUpdates.Archive.InvalidEntryPath");
                }
                if (string.Equals(
                        normalized,
                        "index.html",
                        StringComparison.OrdinalIgnoreCase))
                {
                    hasRootIndex = true;
                }
                expandedBytes = checked(expandedBytes + entry.Length);
                if (expandedBytes > MaximumExpandedBytes)
                    return SharedResourceText.Get("AppUpdates.Archive.ExpandedSizeLimit", MaximumExpandedBytes / (1024 * 1024));
            }

            return hasRootIndex
                ? null
                : SharedResourceText.Get("AppUpdates.Archive.MissingRootIndex");
        }
        catch (Exception exception) when (
            exception is InvalidDataException or IOException or OverflowException)
        {
            return SharedResourceText.Get("AppUpdates.Archive.InvalidZip");
        }
    }

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
