namespace Jiaowu.Plugin.Abstractions;

public sealed class PluginManifest
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string Version { get; init; }
    public required string PublisherId { get; init; }
    public required string HostApiVersion { get; init; }
    public string Category { get; init; } = "扩展插件";
    public required string BackendAssembly { get; init; }
    public required string ModuleType { get; init; }
    public IReadOnlyList<string> Capabilities { get; init; } = [];
}
