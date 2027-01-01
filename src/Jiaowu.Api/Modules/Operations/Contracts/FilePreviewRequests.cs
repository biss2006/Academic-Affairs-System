using System.ComponentModel.DataAnnotations;
using Jiaowu.Api.Domain.System;

namespace Jiaowu.Api.Modules.Operations.Contracts;

public sealed record FilePreviewRequest(bool Enabled, FilePreviewMode Mode,
    [MaxLength(2048)] string? Endpoint, [MaxLength(512)] string? PublicBaseUrl);
