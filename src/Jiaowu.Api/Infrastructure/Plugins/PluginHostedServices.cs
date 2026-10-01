using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Plugin.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Plugins;

public sealed class PluginActivationReconciler(
    IServiceScopeFactory scopeFactory,
    PluginStartupState startupState,
    ILogger<PluginActivationReconciler> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var state in startupState.Plugins)
        {
            if (state.ReleaseId == Guid.Empty) continue;
            var target = await db.PluginPackageReleases.SingleOrDefaultAsync(
                x => x.Id == state.ReleaseId,
                cancellationToken);
            if (target is null) continue;

            if (!state.Loaded)
            {
                target.Status = PluginPackageStatus.Failed;
                target.FailureMessage = state.Error?[..Math.Min(state.Error.Length, 1000)];
                target.UpdatedAt = DateTime.UtcNow;
                logger.LogError(
                    "插件 {PluginId} {Version} 启动失败：{Error}",
                    state.PluginId,
                    state.Version,
                    state.Error);
                continue;
            }

            var previous = await db.PluginPackageReleases
                .Where(x => x.PluginId == state.PluginId &&
                    x.Id != state.ReleaseId &&
                    x.Status == PluginPackageStatus.Active)
                .ToListAsync(cancellationToken);
            foreach (var release in previous)
                release.Status = PluginPackageStatus.Superseded;
            target.Status = PluginPackageStatus.Active;
            target.FailureMessage = null;
            target.UpdatedAt = DateTime.UtcNow;

            var installation = await db.PluginInstallations.SingleOrDefaultAsync(
                x => x.PluginId == state.PluginId,
                cancellationToken);
            if (installation is null)
            {
                db.PluginInstallations.Add(new PluginInstallation
                {
                    PluginId = state.PluginId,
                    InstalledVersion = state.Version,
                    IsEnabled = true
                });
            }
            else
            {
                installation.InstalledVersion = state.Version;
                installation.UpdatedAt = DateTime.UtcNow;
            }
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public sealed class PluginBackgroundTaskWorker(
    IServiceScopeFactory scopeFactory,
    IEnumerable<IPluginBackgroundTask> tasks,
    ILogger<PluginBackgroundTaskWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var schedule = tasks.ToDictionary(
            task => task,
            _ => DateTime.UtcNow);
        if (schedule.Count == 0) return;
        while (!stoppingToken.IsCancellationRequested)
        {
            var now = DateTime.UtcNow;
            foreach (var (task, nextRun) in schedule.ToArray())
            {
                if (nextRun > now) continue;
                try
                {
                    await using var scope = scopeFactory.CreateAsyncScope();
                    await task.ExecuteAsync(scope.ServiceProvider, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception exception)
                {
                    logger.LogError(
                        exception,
                        "插件 {PluginId} 后台任务 {TaskName} 执行失败",
                        task.PluginId,
                        task.Name);
                }
                schedule[task] = DateTime.UtcNow.Add(
                    task.Interval < TimeSpan.FromSeconds(30)
                        ? TimeSpan.FromSeconds(30)
                        : task.Interval);
            }
            await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
        }
    }
}
