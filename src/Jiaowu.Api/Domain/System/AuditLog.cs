using Jiaowu.Api.Domain.Common;

namespace Jiaowu.Api.Domain.System;

public sealed class AuditLog : EntityBase
{
    public Guid? UserId { get; set; }
    public string? UserName { get; set; }
    public required string Method { get; set; }
    public required string Path { get; set; }
    public int StatusCode { get; set; }
    public string? IpAddress { get; set; }
    public string? RequestId { get; set; }
    public long DurationMilliseconds { get; set; }
    public string? UserAgent { get; set; }
    public string? ErrorType { get; set; }
}
