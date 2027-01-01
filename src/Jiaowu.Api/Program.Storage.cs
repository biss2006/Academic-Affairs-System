using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Observability;
using Jiaowu.Api.Infrastructure.Persistence;
using CaptchaKit.AspNetCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

public partial class Program
{
    internal static void AddStorageAndCache(
        WebApplicationBuilder builder,
        DatabaseOptions databaseOptions,
        AppCacheOptions cacheOptions)
    {
        builder.Services.AddDbContext<AppDbContext>((services, options) =>
        {
            options.AddInterceptors(
                services.GetRequiredService<DatabaseCommandTelemetryInterceptor>());

            if (databaseOptions.Provider.Equals("SQLite", StringComparison.OrdinalIgnoreCase))
            {
                var sqliteConnectionString = builder.Configuration.GetConnectionString("SQLite")
                    ?? throw new InvalidOperationException("缺少 ConnectionStrings:SQLite。");
                var sqliteBuilder = new SqliteConnectionStringBuilder(sqliteConnectionString);
                if (!Path.IsPathRooted(sqliteBuilder.DataSource))
                {
                    sqliteBuilder.DataSource = Path.GetFullPath(
                        sqliteBuilder.DataSource,
                        builder.Environment.ContentRootPath);
                }
                Directory.CreateDirectory(
                    Path.GetDirectoryName(sqliteBuilder.DataSource)
                    ?? builder.Environment.ContentRootPath);
                options.UseSqlite(sqliteBuilder.ConnectionString);
                return;
            }

            if (!databaseOptions.Provider.Equals("MySql", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"不支持数据库 Provider '{databaseOptions.Provider}'，可选值为 SQLite、MySql。");
            }

            var connectionString = builder.Configuration.GetConnectionString("MySql");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                throw new InvalidOperationException(
                    "缺少 MySQL 连接串。请通过 ConnectionStrings__MySql 环境变量配置。");
            }
            options.UseMySQL(
                MySqlConnectionStringPolicy.ForApplication(connectionString),
                mySqlOptions =>
                {
                    mySqlOptions.CommandTimeout(databaseOptions.CommandTimeoutSeconds);
                    mySqlOptions.EnableRetryOnFailure(
                        maxRetryCount: 5,
                        maxRetryDelay: TimeSpan.FromSeconds(10),
                        errorNumbersToAdd: null);
                });
        });

        var redisConnectionString = builder.Configuration.GetConnectionString("Redis");
        if (cacheOptions.Enabled && !string.IsNullOrWhiteSpace(redisConnectionString))
        {
            builder.Services.AddStackExchangeRedisCache(options =>
                options.Configuration = redisConnectionString);
        }
        else
        {
            builder.Services.AddDistributedMemoryCache();
        }
        builder.Services.AddHybridCache(options =>
        {
            options.MaximumKeyLength = 512;
            options.MaximumPayloadBytes = cacheOptions.MaximumPayloadKilobytes * 1024;
        });
        builder.Services.AddCaptchaKit(options =>
        {
            options.CodeLength = 5;
            options.Lifetime = TimeSpan.FromMinutes(2);
            options.CacheKeyPrefix = "jiaowu:login-captcha:";
        });
        if (cacheOptions.Enabled && !string.IsNullOrWhiteSpace(redisConnectionString))
        {
            builder.Services.AddCaptchaKitRedisStore(redisConnectionString);
        }
        builder.Services.AddSingleton<IAppCache, HybridAppCache>();
    }
}
