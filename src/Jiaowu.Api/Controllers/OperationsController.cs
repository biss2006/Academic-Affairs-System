using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Infrastructure.Operations;
using Jiaowu.Api.Infrastructure.BackgroundJobs;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Observability;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Operations.Application.Commands;
using Jiaowu.Api.Modules.Operations.Application.Queries;
using Jiaowu.Api.Modules.Operations.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jiaowu.Api.Controllers;

[ApiController]
[Authorize(Policy = AppPermissions.OperationsView)]
[Route("api/operations")]
public sealed class OperationsController(
    AppDbContext db,
    OperationalHealthService healthService,
    DatabaseBackupService backupService,
    PerformanceReportService performanceReportService,
    OperationsOptions options,
    ILogger<OperationsController>? logger = null) : ControllerBase
{
    [HttpGet("performance")]
    public async Task<ActionResult<PerformanceReport>> GetPerformance(
        [FromQuery] string? range = "1h",
        CancellationToken cancellationToken = default)
    {
        try
        {
            return Ok(await performanceReportService.GetAsync(
                range,
                cancellationToken));
        }
        catch (ArgumentOutOfRangeException)
        {
            return ValidationProblem(
                SharedResourceText.Get("Operations.Messages.UnsupportedPerformanceWindow"));
        }
    }

    [HttpGet("summary")]
    public async Task<ActionResult<OperationsSummary>> GetSummary(
        CancellationToken cancellationToken)
    {
        var health = await healthService.CheckAsync(cancellationToken);
        var backups = await backupService.ListAsync(cancellationToken);
        var overview = await new OperationsOverview(db, options).ReadAsync(health, backups, cancellationToken);
        return Ok(new OperationsSummary(DateTime.UtcNow, health, overview.Counters, overview.Alerts, backups.FirstOrDefault()));
    }

    [HttpGet("health")]
    public async Task<ActionResult<OperationalHealthSnapshot>> GetHealth(
        CancellationToken cancellationToken) =>
        Ok(await healthService.CheckAsync(cancellationToken));

    [HttpGet("swagger")]
    public async Task<ActionResult<SwaggerDocumentationSettings>> GetSwaggerSettings(
        CancellationToken cancellationToken) =>
        Ok(new SwaggerDocumentationSettings(await new OperationsQueries(db).IsSwaggerEnabledAsync(cancellationToken)));

    [HttpPut("swagger")]
    [Authorize(Policy = AppPermissions.OperationsManage)]
    public async Task<ActionResult<SwaggerDocumentationSettings>> UpdateSwaggerSettings(
        UpdateSwaggerDocumentationSettings request,
        CancellationToken cancellationToken) =>
        Ok(await new SwaggerSettingsCommand(db).UpdateAsync(request, cancellationToken));

    [HttpGet("audit-logs")]
    public async Task<ActionResult<PagedResult<AuditLogItem>>> GetAuditLogs(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? method = null,
        [FromQuery] int? statusCode = null,
        [FromQuery] string? userName = null,
        [FromQuery] string? path = null,
        [FromQuery] string? requestId = null,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null,
        CancellationToken cancellationToken = default)
    {
        var pagingError = ValidatePaging(page, pageSize);
        if (pagingError is not null) return pagingError;
        var rangeError = ValidateRange(from, to);
        if (rangeError is not null) return rangeError;
        return Ok(await new OperationsQueries(db).AuditLogsAsync(
            page, pageSize, method, statusCode, userName, path, requestId, from, to, cancellationToken));
    }

    [HttpGet("failed-jobs")]
    public async Task<ActionResult<PagedResult<FailedBackgroundJobItem>>>
        GetFailedJobs(
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20,
            [FromQuery] string? kind = null,
            [FromQuery] DateTime? from = null,
            [FromQuery] DateTime? to = null,
            CancellationToken cancellationToken = default)
    {
        var pagingError = ValidatePaging(page, pageSize);
        if (pagingError is not null) return pagingError;
        var rangeError = ValidateRange(from, to);
        if (rangeError is not null) return rangeError;

        var normalizedKind = FailedJobQueries.ParseKind(kind);
        if (kind is not null && normalizedKind is null)
            return ValidationProblem(SharedResourceText.Get("Operations.Messages.InvalidJobType"));

        var effectiveFrom = from ?? DateTime.UtcNow.AddDays(-30);
        return Ok(await new FailedJobQueries(db).ReadAsync(normalizedKind, effectiveFrom, to,
            page, pageSize, FailedJobPresentation.Present, cancellationToken));
    }

    [HttpPost("jobs/recover-expired")]
    [Authorize(Policy = AppPermissions.OperationsManage)]
    public async Task<ActionResult<int>> RecoverExpiredJobs(CancellationToken cancellationToken) =>
        Ok(await BackgroundJobRecovery.RecoverExpiredAsync(db, cancellationToken));

    [HttpGet("backups")]
    public async Task<ActionResult<IReadOnlyCollection<BackupArtifact>>> GetBackups(
        CancellationToken cancellationToken) =>
        Ok(await backupService.ListAsync(cancellationToken));

    [HttpPost("backups")]
    [Authorize(Policy = AppPermissions.OperationsManage)]
    public async Task<ActionResult<BackupArtifact>> CreateBackup(
        CreateBackupRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var artifact = await backupService.CreateAsync(
                request.Note,
                cancellationToken);
            return CreatedAtAction(
                nameof(GetBackups),
                new { id = artifact.Id },
                artifact);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger?.LogError(exception, "Database backup failed");
            return Problem(
                title: SharedResourceText.Get("Operations.Backup.Failed"),
                detail: SharedResourceText.Get("Operations.Backup.CheckLogs"),
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    [HttpPost("backups/{backupId}/restore-drill")]
    [Authorize(Policy = AppPermissions.OperationsManage)]
    public async Task<ActionResult<RestoreDrillResult>> RunRestoreDrill(
        string backupId,
        RestoreDrillRequest request,
        CancellationToken cancellationToken)
    {
        if (!request.Confirmation.Equals(
                "RESTORE_DRILL",
                StringComparison.Ordinal))
        {
            return ValidationProblem(
                SharedResourceText.Get("Operations.Messages.RestoreDrillConfirmationRequired"));
        }

        try
        {
            return Ok(await backupService.RunRestoreDrillAsync(
                backupId,
                cancellationToken));
        }
        catch (FileNotFoundException)
        {
            return NotFound(new ProblemDetails
            {
                Title = SharedResourceText.Get("Operations.Messages.BackupUnavailable"),
                Detail = SharedResourceText.Get("Operations.Messages.BackupFileMissing"),
                Status = StatusCodes.Status404NotFound
            });
        }
    }

    private ActionResult? ValidatePaging(int page, int pageSize)
    {
        if (page is < 1 or > 100000 || pageSize is < 1 or > 100)
        {
            return ValidationProblem(
                SharedResourceText.Get("Operations.Messages.InvalidPagination"));
        }
        return null;
    }

    private ActionResult? ValidateRange(DateTime? from, DateTime? to)
    {
        if (from.HasValue && to.HasValue && from.Value > to.Value)
            return ValidationProblem(SharedResourceText.Get("Operations.Messages.InvalidDateRange"));
        return null;
    }
}
