namespace Jiaowu.Api.Infrastructure.Plugins;

public sealed class PluginPlatformOptions
{
    public const string SectionName = "Plugins";

    public string StoragePath { get; set; } = "data/plugins";
    public int MaximumPackageMegabytes { get; set; } = 20;
    public List<TrustedPluginPublisher> TrustedPublishers { get; set; } = [];
}

public sealed class TrustedPluginPublisher
{
    public required string Id { get; set; }
    public required string PublicKeyPath { get; set; }
}
