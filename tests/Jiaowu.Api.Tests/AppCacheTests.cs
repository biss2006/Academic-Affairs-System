using System.Text.Json;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Logging.Abstractions;
using StackExchange.Redis;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Timetables;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Jiaowu.Api.Tests;

public sealed class AppCacheTests
{
    [Fact]
    public void Statistics_keys_isolate_data_scope_college_and_filters()
    {
        var firstCollege = Guid.NewGuid();
        var secondCollege = Guid.NewGuid();
        var term = Guid.NewGuid().ToString("N");

        var first = AppCacheKeys.Statistics(
            "grades",
            "College",
            firstCollege,
            term,
            "-");
        var otherCollege = AppCacheKeys.Statistics(
            "grades",
            "College",
            secondCollege,
            term,
            "-");
        var otherScope = AppCacheKeys.Statistics(
            "grades",
            "All",
            firstCollege,
            term,
            "-");
        var otherFilter = AppCacheKeys.Statistics(
            "grades",
            "College",
            firstCollege,
            Guid.NewGuid().ToString("N"),
            "-");

        Assert.NotEqual(first, otherCollege);
        Assert.NotEqual(first, otherScope);
        Assert.NotEqual(first, otherFilter);
        Assert.Equal(
            first,
            AppCacheKeys.Statistics(
                " GRADES ",
                "COLLEGE",
                firstCollege,
                term,
                null));
    }

    [Fact]
    public async Task Hybrid_cache_reuses_value_and_tag_invalidation_reloads_source()
    {
        await using var provider = CreateProvider(enabled: true);
        var cache = provider.GetRequiredService<IAppCache>();
        var sourceCalls = 0;
        var key = $"test:{Guid.NewGuid():N}";

        Task<int> Load(CancellationToken _)
        {
            sourceCalls++;
            return Task.FromResult(sourceCalls);
        }

        var first = await cache.GetOrCreateAsync(
            key,
            Load,
            AppCacheProfile.ReferenceData,
            [AppCacheTags.BaseData],
            CancellationToken.None);
        var second = await cache.GetOrCreateAsync(
            key,
            Load,
            AppCacheProfile.ReferenceData,
            [AppCacheTags.BaseData],
            CancellationToken.None);

        Assert.Equal(1, first);
        Assert.Equal(1, second);
        Assert.Equal(1, sourceCalls);

        await cache.RemoveByTagAsync(AppCacheTags.BaseData);
        var afterInvalidation = await cache.GetOrCreateAsync(
            key,
            Load,
            AppCacheProfile.ReferenceData,
            [AppCacheTags.BaseData],
            CancellationToken.None);

        Assert.Equal(2, afterInvalidation);
        Assert.Equal(2, sourceCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cache_timeout_reads_source_once_and_tag_timeout_is_nonfatal(bool duringWrite)
    {
        var cache = new HybridAppCache(new TimeoutCache(duringWrite), new AppCacheOptions(),
            new TestHostEnvironment(), NullLogger<HybridAppCache>.Instance);
        var calls = 0;
        var result = await cache.GetOrCreateAsync("key", _ => Task.FromResult(++calls),
            AppCacheProfile.Analytics, [AppCacheTags.Analytics], default);
        Assert.Equal(1, result);
        Assert.Equal(1, calls);
        await cache.RemoveByTagAsync(AppCacheTags.Analytics);

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cache.GetOrCreateAsync("other",
            _ => Task.FromResult(++calls), AppCacheProfile.Analytics, [], cancelled.Token));
        Assert.Equal(1, calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Source_redis_failure_is_propagated_once(bool timeout)
    {
        await using var provider = CreateProvider(true);
        var cache = provider.GetRequiredService<IAppCache>();
        Exception failure = timeout ? new RedisTimeoutException(CommandFlags.None, "source", CommandStatus.Sent) : new RedisException("source");
        var calls = 0;
        var actual = await Record.ExceptionAsync(() => cache.GetOrCreateAsync<int>("key", _ =>
        {
            calls++;
            return Task.FromException<int>(failure);
        }, AppCacheProfile.Analytics, [], default));
        Assert.Same(failure, actual);
        Assert.Equal(1, calls);
    }

    [Fact]
    public async Task Concurrent_waiters_share_the_source_failure_without_retrying()
    {
        await using var provider = CreateProvider(true);
        var cache = provider.GetRequiredService<IAppCache>();
        var source = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        Task<int> Load() => cache.GetOrCreateAsync("shared", _ =>
        {
            Interlocked.Increment(ref calls);
            return source.Task;
        }, AppCacheProfile.Analytics, [], default);

        var first = Load();
        var second = Load();
        var error = new RedisException("source");
        source.SetException(error);
        Assert.Same(error, await Record.ExceptionAsync(() => first));
        Assert.Same(error, await Record.ExceptionAsync(() => second));
        Assert.Equal(1, calls);
    }

    private sealed class TimeoutCache(bool duringWrite) : HybridCache
    {
        public override async ValueTask<T> GetOrCreateAsync<TState, T>(string key, TState state,
            Func<TState, CancellationToken, ValueTask<T>> factory, HybridCacheEntryOptions? options = null,
            IEnumerable<string>? tags = null, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (duringWrite)
                await factory(state, cancellationToken);
            throw new RedisTimeoutException(CommandFlags.None, "cache", CommandStatus.Sent);
        }

        public override ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default) =>
            throw new RedisTimeoutException(CommandFlags.None, "tag", CommandStatus.Sent);

        public override ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public override ValueTask SetAsync<T>(string key, T value, HybridCacheEntryOptions? options = null,
            IEnumerable<string>? tags = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    [Fact]
    public async Task Disabled_cache_always_uses_source()
    {
        await using var provider = CreateProvider(enabled: false);
        var cache = provider.GetRequiredService<IAppCache>();
        var sourceCalls = 0;

        Task<int> Load(CancellationToken _)
        {
            sourceCalls++;
            return Task.FromResult(sourceCalls);
        }

        var first = await cache.GetOrCreateAsync(
            "disabled",
            Load,
            AppCacheProfile.ReferenceData,
            [],
            CancellationToken.None);
        var second = await cache.GetOrCreateAsync(
            "disabled",
            Load,
            AppCacheProfile.ReferenceData,
            [],
            CancellationToken.None);

        Assert.Equal(1, first);
        Assert.Equal(2, second);
    }

    [Fact]
    public async Task Timetable_data_round_trips_through_distributed_cache()
    {
        IDistributedCache distributedCache = new SharedDistributedCache(
            new MemoryDistributedCache(
                Options.Create(new MemoryDistributedCacheOptions())));
        var keyPrefix = $"tests:{Guid.NewGuid():N}";
        await using var writer = CreateProvider(true, distributedCache, keyPrefix);
        var source = CreateTimetableData();

        await writer.GetRequiredService<IAppCache>().GetOrCreateAsync(
            "timetable",
            _ => Task.FromResult(source),
            AppCacheProfile.PublishedTimetable,
            [AppCacheTags.Timetables],
            CancellationToken.None);

        await using var reader = CreateProvider(true, distributedCache, keyPrefix);
        var sourceCalled = false;
        var result = await reader.GetRequiredService<IAppCache>().GetOrCreateAsync(
            "timetable",
            _ =>
            {
                sourceCalled = true;
                return Task.FromResult(source);
            },
            AppCacheProfile.PublishedTimetable,
            [AppCacheTags.Timetables],
            CancellationToken.None);

        Assert.False(sourceCalled);
        Assert.Equal(source.Term.Id, result.Term.Id);
        Assert.Equal(source.Plan!.Id, result.Plan!.Id);
        Assert.Equal("缓存测试课程", result.Entries.Single().CourseName);
        Assert.Equal(new TimeOnly(8, 45), result.Slots.Single().EndsAt);
    }

    [Theory]
    [InlineData(AppCacheProfile.Analytics, AppCacheTags.StudentAcademicStatistics)]
    [InlineData(AppCacheProfile.PublishedTimetable, AppCacheTags.Timetables)]
    public async Task Shared_tag_invalidation_reloads_new_readers_without_flushing_other_tags_or_environments(
        AppCacheProfile profile, string tag)
    {
        var shared = new SharedDistributedCache(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())));
        var prefix = $"tests:{Guid.NewGuid():N}";
        await using var writer = CreateProvider(true, shared, prefix);
        await using var peer = CreateProvider(true, shared, prefix);
        await using var other = CreateProvider(true, shared, prefix, Environments.Staging);
        var calls = 0;
        Task<int> Read(ServiceProvider instance, string key, string entryTag) =>
            instance.GetRequiredService<IAppCache>().GetOrCreateAsync(key,
                _ => Task.FromResult(++calls), profile, [entryTag], default);

        Assert.Equal(1, await Read(writer, "target", tag));
        Assert.Equal(2, await Read(writer, "unrelated", AppCacheTags.BaseData));
        Assert.Equal(3, await Read(other, "target", tag));
        Assert.Equal(1, await Read(peer, "target", tag));
        await writer.GetRequiredService<IAppCache>().RemoveByTagAsync(tag);

        await using var cold = CreateProvider(true, shared, prefix);
        await using var coldOther = CreateProvider(true, shared, prefix, Environments.Staging);
        Assert.Equal(2, await Read(cold, "unrelated", AppCacheTags.BaseData));
        Assert.Equal(3, await Read(coldOther, "target", tag));
        Assert.IsType<MemoryCache>(peer.GetRequiredService<IMemoryCache>()).Compact(1);
        Assert.Equal(4, await Read(peer, "target", tag));
        Assert.Equal(4, await Read(cold, "target", tag));
        Assert.Equal(4, await Read(writer, "target", tag));

        // Simulate eviction of the peer's local entry after another instance has repopulated L2.
        Assert.IsType<MemoryCache>(peer.GetRequiredService<IMemoryCache>()).Compact(1);
        Assert.Equal(4, await Read(peer, "target", tag));
        Assert.Equal(4, calls);
    }

    [Fact]
    public async Task Late_timetable_fill_cannot_replace_the_generation_created_by_a_publish()
    {
        var shared = new SharedDistributedCache(new MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())));
        var prefix = $"tests:{Guid.NewGuid():N}";
        await using var reader = CreateProvider(true, shared, prefix);
        await using var publisher = CreateProvider(true, shared, prefix);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<int> Read(ServiceProvider provider, Func<CancellationToken, Task<int>> load) =>
            provider.GetRequiredService<IAppCache>().GetOrCreateAsync("schedule", load,
                AppCacheProfile.PublishedTimetable, [AppCacheTags.BaseData, AppCacheTags.Timetables], default);

        var previous = Read(reader, _ =>
        {
            started.SetResult();
            return release.Task;
        });
        try
        {
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await publisher.GetRequiredService<IAppCache>().RemoveByTagAsync(AppCacheTags.Timetables);
            Assert.Equal(2, await Read(publisher, _ => Task.FromResult(2)));
        }
        finally
        {
            release.TrySetResult(1);
        }
        Assert.Equal(1, await previous);
        await using var next = CreateProvider(true, shared, prefix);
        Assert.Equal(2, await Read(next, _ => Task.FromResult(3)));
    }

    [Fact]
    public async Task Analytics_json_round_trips_through_distributed_cache()
    {
        IDistributedCache distributedCache = new SharedDistributedCache(
            new MemoryDistributedCache(
                Options.Create(new MemoryDistributedCacheOptions())));
        var keyPrefix = $"tests:{Guid.NewGuid():N}";
        var source = JsonSerializer.SerializeToElement(new
        {
            totals = new { totalCourses = 3 }
        });

        await using (var writer = CreateProvider(
                         true,
                         distributedCache,
                         keyPrefix))
        {
            await writer.GetRequiredService<IAppCache>().GetOrCreateAsync(
                "statistics:courses",
                _ => Task.FromResult(source),
                AppCacheProfile.Analytics,
                [AppCacheTags.Analytics],
                CancellationToken.None);
        }

        await using var reader = CreateProvider(
            true,
            distributedCache,
            keyPrefix);
        var sourceCalled = false;
        var result = await reader.GetRequiredService<IAppCache>()
            .GetOrCreateAsync(
                "statistics:courses",
                _ =>
                {
                    sourceCalled = true;
                    return Task.FromResult(source);
                },
                AppCacheProfile.Analytics,
                [AppCacheTags.Analytics],
                CancellationToken.None);

        Assert.False(sourceCalled);
        Assert.Equal(
            3,
            result.GetProperty("totals")
                .GetProperty("totalCourses")
                .GetInt32());
    }

    private static ServiceProvider CreateProvider(
        bool enabled,
        IDistributedCache? distributedCache = null,
        string? keyPrefix = null,
        string environment = "Development")
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddHybridCache();
        if (distributedCache is not null)
            services.AddSingleton(distributedCache);
        services.AddSingleton(new AppCacheOptions
        {
            Enabled = enabled,
            KeyPrefix = keyPrefix ?? $"tests:{Guid.NewGuid():N}"
        });
        services.AddSingleton<IHostEnvironment>(new TestHostEnvironment { EnvironmentName = environment });
        services.AddSingleton<IAppCache, HybridAppCache>();
        return services.BuildServiceProvider();
    }

    private static TimetableData CreateTimetableData()
    {
        var termId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var taskId = Guid.NewGuid();
        return new TimetableData(
            new TimetableTermDto(
                termId,
                "2026-2027 学年第一学期",
                "2026-2027",
                TermSeason.Autumn,
                new DateOnly(2026, 9, 1),
                new DateOnly(2027, 1, 20),
                true),
            new TimetableSubjectDto(
                Guid.NewGuid(),
                "SE202601",
                "软件工程 2026 级 1 班",
                TimetableResourceType.Class,
                2026,
                Guid.NewGuid(),
                "软件工程",
                Guid.NewGuid(),
                "计算机学院",
                null,
                null,
                null),
            null,
            null,
            new TimetablePlanDto(
                planId,
                "正式课表",
                "V1",
                SchedulePlanStatus.Published,
                DateTime.UtcNow,
                DateTime.UtcNow),
            [
                new TimetableSlotDto(
                    1,
                    "第 1 节",
                    new TimeOnly(8, 0),
                    new TimeOnly(8, 45))
            ],
            [
                new TimetableEntryDto(
                    Guid.NewGuid(),
                    taskId,
                    "TASK-001",
                    "缓存测试教学班",
                    "CACHE-01",
                    "缓存测试课程",
                    ["测试教师"],
                    ["软件工程 2026 级 1 班"],
                    "第一教学楼 101",
                    "第一教学楼",
                    "主校区",
                    1,
                    1,
                    2,
                    1,
                    16,
                    WeekPattern.All,
                    null)
            ],
            [],
            []);
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ApplicationName { get; set; } = nameof(AppCacheTests);
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed class SharedDistributedCache(IDistributedCache inner)
        : IDistributedCache
    {
        public byte[]? Get(string key) => inner.Get(key);

        public Task<byte[]?> GetAsync(
            string key,
            CancellationToken token = default) =>
            inner.GetAsync(key, token);

        public void Refresh(string key) => inner.Refresh(key);

        public Task RefreshAsync(
            string key,
            CancellationToken token = default) =>
            inner.RefreshAsync(key, token);

        public void Remove(string key) => inner.Remove(key);

        public Task RemoveAsync(
            string key,
            CancellationToken token = default) =>
            inner.RemoveAsync(key, token);

        public void Set(
            string key,
            byte[] value,
            DistributedCacheEntryOptions options) =>
            inner.Set(key, value, options);

        public Task SetAsync(
            string key,
            byte[] value,
            DistributedCacheEntryOptions options,
            CancellationToken token = default) =>
            inner.SetAsync(key, value, options, token);
    }
}
