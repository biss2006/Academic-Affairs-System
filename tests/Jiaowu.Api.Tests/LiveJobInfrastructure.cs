using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.BackgroundJobs;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Exams;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Modules.Examinations.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using RabbitMQ.Client;
using StackExchange.Redis;

namespace Jiaowu.Api.Tests;

internal static class LiveJobInfrastructure
{
    internal static async Task VerifyAsync(AppDbContext db, string database)
    {
        var prefix = $"jiaowu-test-{Guid.NewGuid():N}";
        var redis = ConfigurationOptions.Parse(Required("JIAOWU_TEST_REDIS"));
        var broker = new Uri(Required("JIAOWU_TEST_RABBITMQ"));
        if (!broker.IsLoopback || broker.Scheme != "amqp" || broker.AbsolutePath != "/" ||
            redis.EndPoints.Count != 1 || redis.EndPoints[0] is not System.Net.IPEndPoint ep ||
            !System.Net.IPAddress.IsLoopback(ep.Address))
            throw new InvalidOperationException("Job acceptance requires isolated loopback services.");
        var credentials = broker.UserInfo.Split(':', 2);
        var rabbit = new RabbitMqOptions
        {
            HostName = broker.Host, Port = broker.Port, UserName = Uri.UnescapeDataString(credentials[0]),
            Password = Uri.UnescapeDataString(credentials[1])
        };
        var jobs = new BackgroundJobOptions { Exchange = prefix, QueuePrefix = prefix, Transport = "RabbitMq" };
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var token = timeout.Token;
        await using var writer = CreateServices(database, redis, jobs, rabbit);
        await using var peer = CreateServices(database, redis, jobs, rabbit);
        var calls = 0;
        Task<int> Read(ServiceProvider services) =>
            services.GetRequiredService<IAppCache>().GetOrCreateAsync("schedule", _ => Task.FromResult(++calls),
                AppCacheProfile.PublishedTimetable, [AppCacheTags.Timetables], token);
        Assert.Equal(1, await Read(writer));
        Assert.Equal(1, await Read(peer));
        await writer.GetRequiredService<IAppCache>().RemoveByTagAsync(AppCacheTags.Timetables, token);
        Assert.IsType<MemoryCache>(peer.GetRequiredService<IMemoryCache>()).Compact(1);
        Assert.Equal(2, await Read(peer));

        var job = new ExamPublishJob
        {
            Kind = ExamPublishJobKind.FormalExam, PlanId = Guid.NewGuid(), RequestedByUserId = Guid.NewGuid()
        };
        job.ActivePlanId = job.PlanId;
        var message = BackgroundJobOutboxMessage.Create(BackgroundJobKind.ExamPublish, job.Id);
        message.State = BackgroundJobOutboxState.Processing;
        message.ProcessingToken = Guid.NewGuid();
        message.LeaseExpiresAt = DateTime.UtcNow.AddMinutes(-1);
        db.AddRange(job, message);
        await db.SaveChangesAsync(token);
        var monitor = new BackgroundJobMonitoringService(db);
        Assert.Equal(1, (await monitor.GetSnapshotAsync(token)).ExpiredLeases);
        Assert.Equal(1, await BackgroundJobRecovery.RecoverExpiredAsync(db, token));

        var publisher = writer.GetRequiredService<BackgroundJobOutboxPublisher>();
        var worker = peer.GetRequiredService<RabbitMqBackgroundJobWorker>();
        await using var connection = await RabbitMqBackgroundJobTopology.CreateConnectionAsync(
            rabbit, "jiaowu-acceptance", 1, token);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: token);
        try
        {
            await publisher.StartAsync(token);
            await WaitForAsync(BackgroundJobOutboxState.Published);
            await worker.StartAsync(token);
            await WaitForAsync(BackgroundJobOutboxState.Completed);
            var delivered = await db.BackgroundJobOutboxMessages.AsNoTracking().SingleAsync(x => x.Id == message.Id, token);
            Assert.Equal(1, delivered.PublishAttempts);
            Assert.Equal(1, delivered.ProcessingAttempts);
            var rejected = await db.ExamPublishJobs.AsNoTracking().SingleAsync(x => x.Id == job.Id, token);
            Assert.Equal(ExamPublishJobStatus.Failed, rejected.Status);
            Assert.Null(rejected.ActivePlanId);
            Assert.Equal(ExamJobText.Store(NotificationText.Resource("Exams.Job.ManagerRequired")), rejected.ErrorMessage);
            Assert.Null((await monitor.GetSnapshotAsync(token)).OldestUnfinishedAt);
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            await publisher.StopAsync(cleanup.Token);
            await worker.StopAsync(cleanup.Token);
            foreach (var kind in RabbitMqBackgroundJobTopology.JobKinds)
            {
                var queue = RabbitMqBackgroundJobTopology.QueueName(jobs, kind);
                await channel.QueueDeleteAsync(queue, false, false, cancellationToken: cleanup.Token);
                await channel.QueueDeleteAsync(queue + ".dead", false, false, cancellationToken: cleanup.Token);
            }
            await channel.ExchangeDeleteAsync(prefix, false, cancellationToken: cleanup.Token);
            await channel.ExchangeDeleteAsync(prefix + ".dead", false, cancellationToken: cleanup.Token);
        }

        async Task WaitForAsync(BackgroundJobOutboxState state)
        {
            while (!await db.BackgroundJobOutboxMessages.AnyAsync(x => x.Id == message.Id && x.State == state, token))
                await Task.Delay(100, token);
        }
    }

    private static string Required(string name) =>
        Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException($"{name} is required.");

    private static ServiceProvider CreateServices(string database, ConfigurationOptions redis,
        BackgroundJobOptions jobs, RabbitMqOptions rabbit)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(options => options.UseMySQL(database));
        services.AddStackExchangeRedisCache(options => options.ConfigurationOptions = redis.Clone());
        services.AddHybridCache();
        services.AddSingleton<IHostEnvironment>(new TestEnvironment());
        services.AddSingleton(new AppCacheOptions { KeyPrefix = jobs.QueuePrefix });
        services.AddSingleton<IAppCache, HybridAppCache>();
        services.AddSingleton(jobs);
        services.AddSingleton(rabbit);
        services.AddSingleton<BackgroundJobTelemetry>();
        services.AddSingleton<IBackgroundJobTransport, RabbitMqBackgroundJobTransport>();
        services.AddSingleton<BackgroundJobOutboxPublisher>();
        services.AddSingleton<BackgroundJobRunner>();
        services.AddSingleton<RabbitMqBackgroundJobWorker>();
        services.AddScoped<ExamPublishJobProcessor>();
        return services.BuildServiceProvider();
    }

    private sealed class TestEnvironment : IHostEnvironment
    {
        public string ApplicationName { get; set; } = nameof(LiveJobInfrastructure);
        public string EnvironmentName { get; set; } = "Acceptance";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
    }
}
