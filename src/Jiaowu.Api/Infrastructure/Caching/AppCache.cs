using System.Runtime.ExceptionServices;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Hybrid;
using StackExchange.Redis;

namespace Jiaowu.Api.Infrastructure.Caching;

public enum AppCacheProfile
{
    ReferenceData,
    PublishedTimetable,
    Analytics
}

public interface IAppCache
{
    Task<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        AppCacheProfile profile,
        IReadOnlyCollection<string> tags,
        CancellationToken cancellationToken);

    ValueTask RemoveByTagAsync(
        string tag,
        CancellationToken cancellationToken = default);
}

public sealed class HybridAppCache(
    HybridCache cache,
    AppCacheOptions options,
    IHostEnvironment environment,
    ILogger<HybridAppCache> logger,
    IDistributedCache? distributedCache = null) : IAppCache
{
    // HybridCache can share a factory failure with all waiters. Preserve its origin across requests.
    private sealed class SourceFailure(Exception cause) : Exception(null, cause)
    {
        public ExceptionDispatchInfo Original { get; } = ExceptionDispatchInfo.Capture(cause);
    }

    private static bool IsRedisFailure(Exception error) => error is RedisException or RedisTimeoutException;

    // HybridCache remembers tag timestamps per process. A short-lived local copy of a
    // shared generation lets a warm peer discover invalidations without polling on every hit.
    private static readonly HybridCacheEntryOptions GenerationOptions = new()
    {
        LocalCacheExpiration = TimeSpan.FromSeconds(5),
        Expiration = TimeSpan.FromDays(1)
    };
    private readonly bool shared = distributedCache is not null and not MemoryDistributedCache;
    private readonly string prefix = BuildPrefix(options.KeyPrefix, environment.EnvironmentName);

    public async Task<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        AppCacheProfile profile,
        IReadOnlyCollection<string> tags,
        CancellationToken cancellationToken)
    {
        if (!options.Enabled)
            return await factory(cancellationToken);

        var sourceCompleted = false;
        T? sourceValue = default;
        try
        {
            var cacheKey = $"{prefix}:{key}";
            if (shared)
            {
                foreach (var tag in tags.Order(StringComparer.Ordinal))
                {
                    var generation = await cache.GetOrCreateAsync(
                        $"{prefix}:generation:{tag}", static _ => ValueTask.FromResult(Guid.NewGuid()),
                        GenerationOptions, cancellationToken: cancellationToken);
                    cacheKey += $":{generation:N}";
                }
            }
            return await cache.GetOrCreateAsync(
                cacheKey,
                async token =>
                {
                    try
                    {
                        sourceValue = await factory(token);
                    }
                    catch (Exception error) when (IsRedisFailure(error))
                    {
                        throw new SourceFailure(error);
                    }
                    sourceCompleted = true;
                    return sourceValue;
                },
                GetEntryOptions(profile),
                tags.Select(tag => $"{prefix}:tag:{tag}"),
                cancellationToken);
        }
        catch (SourceFailure failure)
        {
            failure.Original.Throw();
            throw;
        }
        catch (Exception exception) when (IsRedisFailure(exception))
        {
            cancellationToken.ThrowIfCancellationRequested();
            logger.LogWarning(
                "Redis cache operation failed for {Profile} ({FailureType}). Using the source value.",
                profile, exception.GetType().Name);
            if (sourceCompleted)
                return sourceValue!;
            return await factory(cancellationToken);
        }
    }

    public async ValueTask RemoveByTagAsync(
        string tag,
        CancellationToken cancellationToken = default)
    {
        if (!options.Enabled)
            return;

        try
        {
            if (shared)
                await cache.SetAsync($"{prefix}:generation:{tag}", Guid.NewGuid(),
                    GenerationOptions, cancellationToken: cancellationToken);
            await cache.RemoveByTagAsync(
                $"{prefix}:tag:{tag}",
                cancellationToken);
        }
        catch (Exception exception) when (IsRedisFailure(exception))
        {
            logger.LogWarning(
                "Redis cache invalidation failed ({FailureType}). TTL will bound staleness.",
                exception.GetType().Name);
        }
    }

    private HybridCacheEntryOptions GetEntryOptions(AppCacheProfile profile) =>
        profile switch
        {
            AppCacheProfile.ReferenceData => new HybridCacheEntryOptions
            {
                Expiration = TimeSpan.FromMinutes(options.ReferenceExpirationMinutes),
                LocalCacheExpiration =
                    TimeSpan.FromSeconds(options.ReferenceLocalExpirationSeconds)
            },
            AppCacheProfile.PublishedTimetable => new HybridCacheEntryOptions
            {
                Expiration = TimeSpan.FromMinutes(options.TimetableExpirationMinutes),
                LocalCacheExpiration =
                    TimeSpan.FromSeconds(options.TimetableLocalExpirationSeconds)
            },
            AppCacheProfile.Analytics => new HybridCacheEntryOptions
            {
                Expiration = TimeSpan.FromMinutes(options.AnalyticsExpirationMinutes),
                LocalCacheExpiration =
                    TimeSpan.FromSeconds(options.AnalyticsLocalExpirationSeconds)
            },
            _ => throw new ArgumentOutOfRangeException(nameof(profile), profile, null)
        };

    private static string BuildPrefix(string configuredPrefix, string environmentName)
    {
        var prefixValue = string.IsNullOrWhiteSpace(configuredPrefix)
            ? "jiaowu:v1"
            : configuredPrefix.Trim().Trim(':');
        var environmentValue = string.Concat(
            environmentName.Trim().ToLowerInvariant()
                .Select(character => char.IsLetterOrDigit(character) ? character : '-'));
        return $"{prefixValue}:{environmentValue}";
    }
}

public sealed class NoOpAppCache : IAppCache
{
    public static NoOpAppCache Instance { get; } = new();

    private NoOpAppCache()
    {
    }

    public Task<T> GetOrCreateAsync<T>(
        string key,
        Func<CancellationToken, Task<T>> factory,
        AppCacheProfile profile,
        IReadOnlyCollection<string> tags,
        CancellationToken cancellationToken) =>
        factory(cancellationToken);

    public ValueTask RemoveByTagAsync(
        string tag,
        CancellationToken cancellationToken = default) =>
        ValueTask.CompletedTask;
}

public static class AppCacheKeys
{
    public const string ActivationOptions = "auth:activation-options";
    public const string Dashboard = "dashboard:summary";
    public const string TimetableOptions = "timetable:options";

    public static string BaseData(string kind) => $"base-data:{kind}";

    public static string PublishedTimetable(
        string resourceType,
        Guid resourceId,
        Guid? academicTermId) =>
        $"timetable:published:{academicTermId?.ToString("N") ?? "current"}:" +
        $"{resourceType}:{resourceId:N}";

    public static string Statistics(
        string area,
        string dataScope,
        Guid? effectiveCollegeId,
        params string?[] filters)
    {
        static string Normalize(string? value) =>
            string.IsNullOrWhiteSpace(value)
                ? "-"
                : value.Trim().ToLowerInvariant();

        var filterPart = filters.Length == 0
            ? "all"
            : string.Join(':', filters.Select(Normalize));
        return $"statistics:v2:{Normalize(area)}:scope:{Normalize(dataScope)}:" +
               $"college:{effectiveCollegeId?.ToString("N") ?? "all"}:{filterPart}";
    }

    public static string CourseGradeStatistics(Guid gradeSheetId) =>
        $"grade-statistics:sheet:{gradeSheetId:N}";

    public static string TeachingTaskGradeAnalytics(Guid gradeSheetId) =>
        $"grade-analytics:sheet:{gradeSheetId:N}:v2";

    public static string StudentAcademicOverview(Guid studentId) =>
        $"student-academic-overview:{studentId:N}:v1";
}

public static class AppCacheTags
{
    public const string BaseData = "base-data";
    public const string Analytics = "analytics";
    public const string CourseGradeStatistics = "grade-statistics";
    public const string StudentAcademicStatistics = "student-academic-statistics";
    public const string Timetables = "timetables";
    public const string TimetableOptions = "timetable:options";

    public static string Timetable(Guid academicTermId) =>
        $"timetable:term:{academicTermId:N}";
}
