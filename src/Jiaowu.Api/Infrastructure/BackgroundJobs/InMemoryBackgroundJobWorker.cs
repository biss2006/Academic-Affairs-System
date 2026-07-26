namespace Jiaowu.Api.Infrastructure.BackgroundJobs;

public sealed class InMemoryBackgroundJobWorker(
    InMemoryBackgroundJobTransport transport,
    BackgroundJobRunner runner,
    ILogger<InMemoryBackgroundJobWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var message in transport.ReadAllAsync(stoppingToken))
            {
                var result = await runner.RunAsync(message, stoppingToken);
                if (result.Outcome != BackgroundJobRunOutcome.Retry)
                    continue;

                await Task.Delay(result.RetryAfter, stoppingToken);
                await transport.PublishAsync(message, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            logger.LogInformation("In-memory background job worker is stopping.");
        }
    }
}
