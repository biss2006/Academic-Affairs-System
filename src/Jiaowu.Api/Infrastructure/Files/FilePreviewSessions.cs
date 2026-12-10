using Microsoft.Extensions.Caching.Memory;

namespace Jiaowu.Api.Infrastructure.Files;

public sealed class FilePreviewSessions : IDisposable
{
    public const int MaxFileBytes = 20 * 1024 * 1024;
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);
    private readonly MemoryCache cache = new(new MemoryCacheOptions { SizeLimit = 128 * 1024 * 1024 });
    private readonly SemaphoreSlim uploadSlots = new(4);

    public async Task<bool> TryStoreAsync(Guid id, string token, string fileName, string userId, IFormFile file, CancellationToken ct)
    {
        if (!await uploadSlots.WaitAsync(0, ct)) return false;
        try
        {
            var bytes = new byte[(int)file.Length];
            await using var stream = file.OpenReadStream();
            await stream.ReadExactlyAsync(bytes, ct);
            cache.Set(id, new PreviewDocument(token, fileName, userId, bytes),
                new MemoryCacheEntryOptions().SetSize(bytes.Length).SetAbsoluteExpiration(Lifetime));
            return cache.TryGetValue(id, out _);
        }
        finally
        {
            uploadSlots.Release();
        }
    }

    public PreviewDocument? Find(Guid id, string? token) =>
        cache.TryGetValue(id, out PreviewDocument? entry) &&
        token is { Length: 64 } && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.ASCII.GetBytes(entry!.Token), System.Text.Encoding.ASCII.GetBytes(token))
            ? entry : null;

    public void Dispose()
    {
        cache.Dispose();
        uploadSlots.Dispose();
    }
}

public sealed record PreviewDocument(string Token, string FileName, string UserId, byte[] Bytes);
