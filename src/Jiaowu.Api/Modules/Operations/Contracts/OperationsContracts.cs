using System.ComponentModel.DataAnnotations;

namespace Jiaowu.Api.Modules.Operations.Contracts;

public sealed record AuditLogItem(
    Guid Id,
    string? UserName,
    string Method,
    string Path,
    int StatusCode,
    string? IpAddress,
    string? RequestId,
    long DurationMilliseconds,
    string? UserAgent,
    string? ErrorType,
    DateTime CreatedAt);

public sealed record FailedBackgroundJobItem(
    Guid Id,
    string Kind,
    string KindLabel,
    string Context,
    string ErrorMessage,
    DateTime CreatedAt,
    DateTime? StartedAt,
    DateTime? CompletedAt,
    int ProcessingAttempts);

public sealed record OperationalAlert(
    string Id,
    string Severity,
    string Source,
    string Title,
    string Detail,
    DateTime OccurredAt);

public sealed record OperationsCounters(
    int AuditEvents24Hours,
    int ServerErrors24Hours,
    int FailedJobs7Days,
    int CriticalAlerts);

public sealed record CreateBackupRequest([MaxLength(200)] string? Note);

public sealed record RestoreDrillRequest([Required] string Confirmation);

public sealed record SwaggerDocumentationSettings(bool IsEnabled);

public sealed record UpdateSwaggerDocumentationSettings(bool IsEnabled);
