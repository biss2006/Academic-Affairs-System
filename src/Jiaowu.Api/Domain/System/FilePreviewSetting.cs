using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.System;

public enum FilePreviewMode
{
    KkFileView,
    Wopi,
    CustomUrl
}

public sealed class FilePreviewSetting : EntityBase
{
    public bool Enabled { get; set; }
    public FilePreviewMode Mode { get; set; }
    [MaxLength(2048)] public string Endpoint { get; set; } = "";
    [MaxLength(512)] public string PublicBaseUrl { get; set; } = "";
}
