using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Jiaowu.Plugin.Abstractions;

namespace Jiaowu.Api.Infrastructure.Plugins;

public sealed record ValidatedPluginPackage(
    PluginManifest Manifest,
    string ManifestJson,
    string Sha256);

public sealed partial class PluginPackageValidator(
    PluginPlatformOptions options,
    IHostEnvironment environment)
{
    private const int MaximumEntries = 256;
    private const long MaximumExpandedBytes = 100L * 1024 * 1024;
    private const int MaximumManifestBytes = 64 * 1024;

    public ValidatedPluginPackage Validate(byte[] package, byte[] signature)
    {
        var maximumBytes = Math.Clamp(options.MaximumPackageMegabytes, 1, 100) *
            1024L * 1024L;
        if (package.LongLength is <= 0 || package.LongLength > maximumBytes)
            throw new PluginPackageException(
                $"插件包必须大于 0 字节且不超过 {maximumBytes / 1024 / 1024} MB。");
        if (signature.Length is <= 0 or > 16 * 1024)
            throw new PluginPackageException("插件签名文件大小无效。");

        string manifestJson;
        PluginManifest manifest;
        try
        {
            using var stream = new MemoryStream(package, writable: false);
            using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
            if (archive.Entries.Count is 0 or > MaximumEntries)
                throw new PluginPackageException(
                    $"插件包文件数量必须在 1 到 {MaximumEntries} 之间。");

            long expandedBytes = 0;
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in archive.Entries)
            {
                var normalized = NormalizeEntryPath(entry.FullName);
                if (!names.Add(normalized))
                    throw new PluginPackageException("插件包包含重复文件路径。");
                expandedBytes = checked(expandedBytes + entry.Length);
                if (expandedBytes > MaximumExpandedBytes)
                    throw new PluginPackageException("插件包解压后的总大小不能超过 100 MB。");
            }

            var manifestEntry = archive.GetEntry("plugin.json")
                ?? throw new PluginPackageException("插件包根目录必须包含 plugin.json。");
            if (manifestEntry.Length is <= 0 or > MaximumManifestBytes)
                throw new PluginPackageException("plugin.json 大小无效。");
            using var reader = new StreamReader(manifestEntry.Open());
            manifestJson = reader.ReadToEnd();
            manifest = JsonSerializer.Deserialize<PluginManifest>(
                manifestJson,
                JsonOptions) ?? throw new PluginPackageException("plugin.json 内容为空。");

            ValidateManifest(manifest, archive);
        }
        catch (PluginPackageException)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is InvalidDataException or IOException or
            JsonException or OverflowException)
        {
            throw new PluginPackageException("插件包不是有效的 ZIP，或 plugin.json 格式错误。");
        }

        VerifySignature(package, signature, manifest.PublisherId);
        return new ValidatedPluginPackage(
            manifest,
            manifestJson,
            Convert.ToHexString(SHA256.HashData(package)).ToLowerInvariant());
    }

    private void VerifySignature(byte[] package, byte[] signature, string publisherId)
    {
        var publisher = options.TrustedPublishers.FirstOrDefault(x =>
            string.Equals(x.Id, publisherId, StringComparison.OrdinalIgnoreCase));
        if (publisher is null)
            throw new PluginPackageException($"发布者“{publisherId}”不在受信任列表中。");

        var keyPath = Path.GetFullPath(
            publisher.PublicKeyPath,
            environment.ContentRootPath);
        if (!File.Exists(keyPath))
            throw new PluginPackageException($"发布者“{publisherId}”的公钥文件不存在。");
        try
        {
            using var rsa = RSA.Create();
            rsa.ImportFromPem(File.ReadAllText(keyPath));
            if (!rsa.VerifyData(
                    package,
                    signature,
                    HashAlgorithmName.SHA256,
                    RSASignaturePadding.Pss))
            {
                throw new PluginPackageException("插件包签名无效或包内容已被修改。");
            }
        }
        catch (PluginPackageException)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is CryptographicException or IOException)
        {
            throw new PluginPackageException("无法读取或解析发布者 RSA 公钥。");
        }
    }

    private static void ValidateManifest(PluginManifest manifest, ZipArchive archive)
    {
        if (!PluginIdRegex().IsMatch(manifest.Id ?? string.Empty))
            throw new PluginPackageException("插件 ID 必须为小写字母开头，并仅包含小写字母、数字、点和连字符。");
        if (!VersionRegex().IsMatch(manifest.Version ?? string.Empty))
            throw new PluginPackageException("插件版本必须使用语义版本，例如 1.2.0。");
        if (!string.Equals(
                manifest.HostApiVersion,
                PluginHostContract.ApiVersion,
                StringComparison.Ordinal))
        {
            throw new PluginPackageException(
                $"插件要求 Host API {manifest.HostApiVersion}，当前平台仅支持 {PluginHostContract.ApiVersion}。");
        }
        if (string.IsNullOrWhiteSpace(manifest.Name) || manifest.Name.Length > 160 ||
            string.IsNullOrWhiteSpace(manifest.Description) || manifest.Description.Length > 1000 ||
            string.IsNullOrWhiteSpace(manifest.PublisherId) || manifest.PublisherId.Length > 100 ||
            string.IsNullOrWhiteSpace(manifest.Category) || manifest.Category.Length > 80)
        {
            throw new PluginPackageException("插件名称、说明、分类或发布者信息无效。");
        }

        var assemblyPath = NormalizeEntryPath(manifest.BackendAssembly);
        if (!assemblyPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
            archive.GetEntry(assemblyPath) is null)
        {
            throw new PluginPackageException("清单指定的后端入口程序集不存在。");
        }
        if (string.IsNullOrWhiteSpace(manifest.ModuleType) || manifest.ModuleType.Length > 300)
            throw new PluginPackageException("插件模块类型无效。");
        if (manifest.Capabilities is null || manifest.Capabilities.Count > 100 ||
            manifest.Capabilities.Any(x =>
                string.IsNullOrWhiteSpace(x) || x.Length > 100))
            throw new PluginPackageException("插件能力声明无效或数量超过 100 个。");
    }

    internal static string NormalizeEntryPath(string path)
    {
        var normalized = (path ?? string.Empty).Replace('\\', '/').Trim().TrimEnd('/');
        if (string.IsNullOrWhiteSpace(normalized) || normalized.StartsWith('/') ||
            normalized.Contains(':') ||
            normalized.Split('/').Any(part => part is "" or "." or ".."))
        {
            throw new PluginPackageException("插件包包含不安全的文件路径。");
        }
        return normalized;
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    [GeneratedRegex(@"^[a-z][a-z0-9]*(?:[.-][a-z0-9]+)+$", RegexOptions.CultureInvariant)]
    private static partial Regex PluginIdRegex();

    [GeneratedRegex(@"^\d+\.\d+\.\d+(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$", RegexOptions.CultureInvariant)]
    private static partial Regex VersionRegex();
}

public sealed class PluginPackageException(string message) : Exception(message);
