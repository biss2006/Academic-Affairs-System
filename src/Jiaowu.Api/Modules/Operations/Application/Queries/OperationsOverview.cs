using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Operations;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Modules.Operations.Contracts;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Modules.Operations.Application.Queries;

internal sealed class OperationsOverview(AppDbContext db, OperationsOptions options)
{
    public async Task<(OperationsCounters Counters, IReadOnlyCollection<OperationalAlert> Alerts)> ReadAsync(
        OperationalHealthSnapshot health, IReadOnlyCollection<BackupArtifact> backups, CancellationToken cancellationToken)
    {
        var since = DateTime.UtcNow.AddHours(-24);
        var auditCount = await db.AuditLogs.AsNoTracking()
            .CountAsync(x => x.CreatedAt >= since, cancellationToken);
        var serverErrorCount = await db.AuditLogs.AsNoTracking()
            .CountAsync(
                x => x.CreatedAt >= since && x.StatusCode >= 500,
                cancellationToken);
        var failedJobCount = await new FailedJobQueries(db).CountAsync(
            DateTime.UtcNow.AddDays(-7),
            cancellationToken);
        var alerts = await BuildAlertsAsync(
            health,
            backups,
            serverErrorCount,
            failedJobCount,
            cancellationToken);
        var counters = new OperationsCounters(auditCount, serverErrorCount, failedJobCount,
            alerts.Count(x => x.Severity == "critical"));
        return (counters, alerts);
    }

    private async Task<IReadOnlyCollection<OperationalAlert>> BuildAlertsAsync(
        OperationalHealthSnapshot health,
        IReadOnlyCollection<BackupArtifact> backups,
        int serverErrorCount,
        int failedJobCount,
        CancellationToken cancellationToken)
    {
        var alerts = health.Components
            .Where(x => x.Status != "healthy")
            .Select(x => new OperationalAlert(
                $"health-{x.Key}",
                x.Status == "unhealthy" ? "critical" : "warning",
                "health",
                SharedResourceText.Get("Operations.Alerts.Health", x.Label),
                x.Detail,
                health.CheckedAt))
            .ToList();

        if (serverErrorCount > 0)
        {
            var latest = await db.AuditLogs.AsNoTracking()
                .Where(x =>
                    x.CreatedAt >= DateTime.UtcNow.AddHours(-24) &&
                    x.StatusCode >= 500)
                .OrderByDescending(x => x.CreatedAt)
                .Select(x => new { x.Path, x.StatusCode, x.CreatedAt })
                .FirstOrDefaultAsync(cancellationToken);
            alerts.Add(new OperationalAlert(
                "http-5xx",
                "critical",
                "audit",
                SharedResourceText.Get("Operations.Alerts.ServerErrors", serverErrorCount),
                latest is null
                    ? SharedResourceText.Get("Operations.Alerts.CheckLogs")
                    : SharedResourceText.Get("Operations.Alerts.LatestError", latest.StatusCode, latest.Path),
                latest?.CreatedAt ?? DateTime.UtcNow));
        }

        if (failedJobCount > 0)
        {
            alerts.Add(new OperationalAlert(
                "failed-jobs",
                "critical",
                "jobs",
                SharedResourceText.Get("Operations.Alerts.FailedJobs", failedJobCount),
                SharedResourceText.Get("Operations.Alerts.FailedJobsDetail"),
                DateTime.UtcNow));
        }

        var retryingFailures = await db.BackgroundJobOutboxMessages.AsNoTracking()
            .CountAsync(
                x => x.State != BackgroundJobOutboxState.Completed &&
                     x.LastError != null,
                cancellationToken);
        if (retryingFailures > 0)
        {
            alerts.Add(new OperationalAlert(
                "retrying-jobs",
                "warning",
                "jobs",
                SharedResourceText.Get("Operations.Alerts.Retrying", retryingFailures),
                SharedResourceText.Get("Operations.Alerts.RetryingDetail"),
                DateTime.UtcNow));
        }

        var latestBackup = backups.FirstOrDefault();
        if (latestBackup is null)
        {
            alerts.Add(new OperationalAlert(
                "backup-missing",
                "critical",
                "backup",
                SharedResourceText.Get("Operations.Alerts.NoBackup"),
                SharedResourceText.Get("Operations.Alerts.NoBackupDetail"),
                DateTime.UtcNow));
        }
        else
        {
            var ageHours = (DateTime.UtcNow - latestBackup.CreatedAt).TotalHours;
            if (ageHours > options.BackupWarningHours)
            {
                alerts.Add(new OperationalAlert(
                    "backup-stale",
                    "warning",
                    "backup",
                    SharedResourceText.Get("Operations.Alerts.StaleBackup", options.BackupWarningHours),
                    SharedResourceText.Get("Operations.Alerts.BackupTime", latestBackup.CreatedAt),
                    latestBackup.CreatedAt));
            }
            if (latestBackup.LastDrillSucceeded == false)
            {
                alerts.Add(new OperationalAlert(
                    "restore-drill-failed",
                    "critical",
                    "backup",
                    SharedResourceText.Get("Operations.Alerts.DrillFailed"),
                    latestBackup.LastDrillDetail ?? SharedResourceText.Get("Operations.Alerts.DrillFailedDetail"),
                    latestBackup.LastDrillAt ?? latestBackup.CreatedAt));
            }
            else if (!latestBackup.LastDrillAt.HasValue)
            {
                alerts.Add(new OperationalAlert(
                    "restore-drill-missing",
                    "warning",
                    "backup",
                    SharedResourceText.Get("Operations.Alerts.DrillPending"),
                    SharedResourceText.Get("Operations.Alerts.DrillPendingDetail"),
                    latestBackup.CreatedAt));
            }
        }

        return alerts
            .OrderBy(x => x.Severity == "critical" ? 0 : 1)
            .ThenByDescending(x => x.OccurredAt)
            .ToArray();
    }
}
