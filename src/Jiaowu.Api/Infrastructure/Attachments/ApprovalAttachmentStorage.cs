using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;

namespace Jiaowu.Api.Infrastructure.Attachments;

// Configuration is supplied by the host; secrets must not be persisted in the database.
public sealed class ApprovalAttachmentStorage(IConfiguration configuration, IWebHostEnvironment environment)
{
    private string LocalRoot
    {
        get
        {
            var root = Path.GetFullPath(configuration["Attachments:LocalPath"] ??
                Path.Combine(environment.ContentRootPath, "data", "attachments"), environment.ContentRootPath);
            if (!string.IsNullOrEmpty(environment.WebRootPath))
            {
                var relative = Path.GetRelativePath(Path.GetFullPath(environment.WebRootPath), root);
                if (relative == "." || relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) && !Path.IsPathRooted(relative))
                    throw new InvalidOperationException("Attachment storage must not be inside the web root.");
            }
            return root;
        }
    }

    private AmazonS3Client CreateS3Client()
    {
        var endpoint = configuration["Attachments:S3:Endpoint"] ?? throw new InvalidOperationException("S3 endpoint is not configured.");
        var region = configuration["Attachments:S3:Region"] ?? "us-east-1";
        var accessKey = configuration["Attachments:S3:AccessKey"] ?? throw new InvalidOperationException("S3 access key is not configured.");
        var secretKey = configuration["Attachments:S3:SecretKey"] ?? throw new InvalidOperationException("S3 secret key is not configured.");
        return new AmazonS3Client(new BasicAWSCredentials(accessKey, secretKey), new AmazonS3Config
        {
            ServiceURL = endpoint, AuthenticationRegion = region, ForcePathStyle = true
        });
    }

    private string Bucket => configuration["Attachments:S3:Bucket"] ?? throw new InvalidOperationException("S3 bucket is not configured.");
    private string LocalFile(string key)
    {
        if (!Guid.TryParseExact(key, "N", out _)) throw new ArgumentException("Invalid storage key.", nameof(key));
        return Path.Combine(LocalRoot, key);
    }

    public async Task PutAsync(string provider, string key, Stream stream, CancellationToken ct)
    {
        _ = LocalFile(key); // Validate generated keys for both storage providers.
        if (provider == "Local")
        {
            Directory.CreateDirectory(LocalRoot);
            await using var target = new FileStream(LocalFile(key), FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true);
            try { await stream.CopyToAsync(target, ct); }
            catch { target.Close(); File.Delete(LocalFile(key)); throw; }
        }
        else if (provider == "S3")
        {
            using var client = CreateS3Client();
            await client.PutObjectAsync(new PutObjectRequest { BucketName = Bucket, Key = key, InputStream = stream, AutoCloseStream = false, ContentType = "application/octet-stream" }, ct);
        }
        else throw new InvalidOperationException("Unknown attachment storage provider.");
    }

    public async Task CopyToAsync(string provider, string key, Stream destination, CancellationToken ct)
    {
        _ = LocalFile(key);
        if (provider == "Local")
        {
            await using var source = new FileStream(LocalFile(key), FileMode.Open, FileAccess.Read, FileShare.Read, 81920, true);
            await source.CopyToAsync(destination, ct);
            return;
        }
        if (provider != "S3") throw new InvalidOperationException("Unknown attachment storage provider.");
        using var client = CreateS3Client();
        using var response = await client.GetObjectAsync(Bucket, key, ct);
        await response.ResponseStream.CopyToAsync(destination, ct);
    }

    public async Task DeleteAsync(string provider, string key, CancellationToken ct)
    {
        _ = LocalFile(key);
        if (provider == "Local") File.Delete(LocalFile(key));
        else if (provider == "S3") { using var client = CreateS3Client(); await client.DeleteObjectAsync(Bucket, key, ct); }
        else throw new InvalidOperationException("Unknown attachment storage provider.");
    }
}
