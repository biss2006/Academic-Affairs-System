using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.System;

public sealed class PluginInstallation : EntityBase
{
    public required string PluginId { get; set; }
    public required string InstalledVersion { get; set; }
    public bool IsEnabled { get; set; } = true;
    public string? ChangedByUserId { get; set; }
}
