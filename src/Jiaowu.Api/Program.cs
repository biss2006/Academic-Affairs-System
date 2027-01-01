using System.Net;
using System.Text.Json.Serialization;
using Jiaowu.Api.Infrastructure.BackgroundJobs;
using Jiaowu.Api.Infrastructure.Branding;
using Jiaowu.Api.Infrastructure.Configuration;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Analytics;
using Jiaowu.Api.Infrastructure.AcademicCalendar;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Localization;
using Jiaowu.Api.Infrastructure.Observability;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.OfficialDocuments;
using Jiaowu.Api.Infrastructure.Operations;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Plugins;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi;
using Microsoft.Extensions.Localization;
using Jiaowu.Api.Infrastructure.Teaching;
using static Program;

EnvironmentFile.Load();

var migrateOnly = args.Contains("--migrate-only", StringComparer.OrdinalIgnoreCase);
var seedDemoData = args.Contains("--seed-demo-data", StringComparer.OrdinalIgnoreCase);
var confirmProductionDemoData = args.Contains(
    "--confirm-production-demo-data",
    StringComparer.OrdinalIgnoreCase);

if (migrateOnly && seedDemoData)
{
    Console.Error.WriteLine(
        "--migrate-only 与 --seed-demo-data 不能同时使用。请先迁移，再单独插入演示数据。");
    Environment.ExitCode = 2;
    return;
}

if (seedDemoData && !confirmProductionDemoData)
{
    Console.Error.WriteLine(
        "插入生产演示数据必须同时传入 --confirm-production-demo-data。");
    Environment.ExitCode = 2;
    return;
}

if (confirmProductionDemoData && !seedDemoData)
{
    Console.Error.WriteLine(
        "--confirm-production-demo-data 只能与 --seed-demo-data 同时使用。");
    Environment.ExitCode = 2;
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");
builder.Services.AddSingleton<IStringLocalizer<SharedResource>, ModuleStringLocalizer>();
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.DefaultRequestCulture = new RequestCulture(AppCultures.Default);
    options.SupportedCultures = [.. AppCultures.Supported];
    options.SupportedUICultures = [.. AppCultures.Supported];
    options.RequestCultureProviders =
    [
        new AcceptLanguageHeaderRequestCultureProvider()
    ];
});
var swaggerDocumentVersion = typeof(Program).Assembly
    .GetCustomAttributes(
        typeof(System.Reflection.AssemblyMetadataAttribute),
        inherit: false)
    .OfType<System.Reflection.AssemblyMetadataAttribute>()
    .SingleOrDefault(x => x.Key == "SwaggerDocumentVersion")?.Value
    ?? "v1";

if (seedDemoData && builder.Environment.IsDevelopment())
{
    Console.Error.WriteLine(
        "--seed-demo-data 仅用于独立的非 Development 演示环境数据库。");
    Environment.ExitCode = 2;
    return;
}

var databaseOptions = builder.Configuration
    .GetSection(DatabaseOptions.SectionName)
    .Get<DatabaseOptions>() ?? new DatabaseOptions();
var brandingOptions = builder.Configuration
    .GetSection(BrandingOptions.SectionName)
    .Get<BrandingOptions>() ?? new BrandingOptions();
if (!brandingOptions.IsValid())
{
    throw new InvalidOperationException(
        "Branding 品牌配置必须完整填写 BrandName、InstitutionName、ProductName、ShortName、Tagline 和 Description。");
}
var cacheOptions = builder.Configuration
    .GetSection(AppCacheOptions.SectionName)
    .Get<AppCacheOptions>() ?? new AppCacheOptions();
var officialDocumentOptions = builder.Configuration
    .GetSection(OfficialDocumentOptions.SectionName)
    .Get<OfficialDocumentOptions>() ?? new OfficialDocumentOptions();
officialDocumentOptions.InstitutionName = brandingOptions.InstitutionName;
var backgroundJobOptions = builder.Configuration
    .GetSection(BackgroundJobOptions.SectionName)
    .Get<BackgroundJobOptions>() ?? new BackgroundJobOptions();
var operationsOptions = builder.Configuration
    .GetSection(OperationsOptions.SectionName)
    .Get<OperationsOptions>() ?? new OperationsOptions();
var jobRole = BackgroundJobHost.ParseRole(backgroundJobOptions);
var observabilityOptions = builder.Configuration
    .GetSection(ObservabilityOptions.SectionName)
    .Get<ObservabilityOptions>() ?? new ObservabilityOptions();
var performanceReportingOptions = builder.Configuration
    .GetSection(PerformanceReportingOptions.SectionName)
    .Get<PerformanceReportingOptions>() ?? new PerformanceReportingOptions();
var clickHouseAnalyticsOptions = builder.Configuration
    .GetSection(ClickHouseAnalyticsOptions.SectionName)
    .Get<ClickHouseAnalyticsOptions>() ?? new ClickHouseAnalyticsOptions();
var rabbitMqOptions = builder.Configuration
    .GetSection(RabbitMqOptions.SectionName)
    .Get<RabbitMqOptions>() ?? new RabbitMqOptions();
var ssoOptions = builder.Configuration
    .GetSection(SsoOptions.SectionName)
    .Get<SsoOptions>() ?? new SsoOptions();
var pluginOptions = builder.Configuration
    .GetSection(PluginPlatformOptions.SectionName)
    .Get<PluginPlatformOptions>() ?? new PluginPlatformOptions();
if (pluginOptions.MaximumPackageMegabytes is < 1 or > 100)
    throw new InvalidOperationException("Plugins:MaximumPackageMegabytes 必须在 1 到 100 之间。");
var trustedProxyAddresses = builder.Configuration
    .GetSection("ReverseProxy:TrustedProxies")
    .Get<string[]>() ?? [];
var trustedProxies = trustedProxyAddresses
    .Select(value =>
    {
        if (!IPAddress.TryParse(value, out var address))
        {
            throw new InvalidOperationException(
                $"ReverseProxy:TrustedProxies contains an invalid IP address: '{value}'.");
        }

        return address;
    })
    .ToArray();

if (ssoOptions.Enabled &&
    (string.IsNullOrWhiteSpace(ssoOptions.ClientId) ||
     !Uri.TryCreate(ssoOptions.Authority, UriKind.Absolute, out var ssoAuthority) ||
     ssoAuthority.Scheme is not ("http" or "https") ||
     (ssoOptions.RequireHttpsMetadata && ssoAuthority.Scheme != "https") ||
     string.IsNullOrWhiteSpace(ssoOptions.UserNameClaim) ||
     (!string.IsNullOrWhiteSpace(ssoOptions.CallbackUrl) &&
      (!Uri.TryCreate(ssoOptions.CallbackUrl, UriKind.Absolute, out var callbackUrl) ||
       callbackUrl.Scheme is not ("http" or "https") ||
       !callbackUrl.AbsolutePath.EndsWith(
           "/signin-keycloak",
           StringComparison.OrdinalIgnoreCase))) ||
     (!string.IsNullOrWhiteSpace(ssoOptions.FrontendBaseUrl) &&
      (!Uri.TryCreate(ssoOptions.FrontendBaseUrl, UriKind.Absolute, out var frontendBaseUrl) ||
       frontendBaseUrl.Scheme is not ("http" or "https")))))
{
    throw new InvalidOperationException(
        "启用 Sso 时必须配置有效的 Authority、ClientId、UserNameClaim、CallbackUrl 和 FrontendBaseUrl；CallbackUrl 必须以 /signin-keycloak 结尾，生产元数据地址必须使用 HTTPS。");
}

if (string.IsNullOrWhiteSpace(officialDocumentOptions.InstitutionName) ||
    string.IsNullOrWhiteSpace(officialDocumentOptions.IssuingOffice) ||
    string.IsNullOrWhiteSpace(officialDocumentOptions.DocumentNumberPrefix))
{
    throw new InvalidOperationException(
        "OfficialDocuments 的 InstitutionName、IssuingOffice 和 DocumentNumberPrefix 不能为空。");
}

if (databaseOptions.Provider.Equals("SQLite", StringComparison.OrdinalIgnoreCase) &&
    !builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException("SQLite 仅允许在 Development 环境使用。生产环境请配置 MySql。");
}

var allowedHosts = builder.Configuration["AllowedHosts"];
if (!builder.Environment.IsDevelopment() &&
    (string.IsNullOrWhiteSpace(allowedHosts) || allowedHosts == "*"))
{
    throw new InvalidOperationException(
        "生产环境必须通过 AllowedHosts 配置明确的访问域名，不能使用通配符。");
}

if (databaseOptions.CommandTimeoutSeconds is < 5 or > 300)
{
    throw new InvalidOperationException(
        "Database:CommandTimeoutSeconds 必须在 5 到 300 秒之间。");
}

if (string.IsNullOrWhiteSpace(observabilityOptions.ServiceName) ||
    observabilityOptions.ServiceName.Length > 100 ||
    observabilityOptions.SlowRequestThresholdMilliseconds is < 1 or > 60000 ||
    observabilityOptions.SlowQueryThresholdMilliseconds is < 1 or > 60000 ||
    observabilityOptions.MaximumSqlTextLength is < 256 or > 20000)
{
    throw new InvalidOperationException(
        "Observability 服务名、慢查询阈值或 SQL 文本长度超出允许范围。");
}

if (performanceReportingOptions.CacheSeconds is < 5 or > 300 ||
    performanceReportingOptions.TimeoutSeconds is < 1 or > 60 ||
    performanceReportingOptions.BearerToken.Length > 8000 ||
    !PerformanceReportingOptions.IsMetricOrLabelName(
        performanceReportingOptions.ServiceLabel) ||
    !PerformanceReportingOptions.IsMetricOrLabelName(
        performanceReportingOptions.RequestDurationMetric) ||
    !PerformanceReportingOptions.IsMetricOrLabelName(
        performanceReportingOptions.DatabaseDurationMetric) ||
    !PerformanceReportingOptions.IsMetricOrLabelName(
        performanceReportingOptions.SlowDatabaseMetric) ||
    !PerformanceReportingOptions.IsMetricOrLabelName(
        performanceReportingOptions.FailedDatabaseMetric) ||
    (performanceReportingOptions.Enabled &&
     !IsHttpUrl(performanceReportingOptions.PrometheusBaseUrl)) ||
    (!string.IsNullOrWhiteSpace(performanceReportingOptions.GrafanaBaseUrl) &&
     !IsHttpUrl(performanceReportingOptions.GrafanaBaseUrl)))
{
    throw new InvalidOperationException(
        "PerformanceReporting 数据源、超时、缓存或指标名称配置无效。");
}

if (cacheOptions.ReferenceExpirationMinutes is < 1 or > 1440 ||
    cacheOptions.TimetableExpirationMinutes is < 1 or > 1440 ||
    cacheOptions.AnalyticsExpirationMinutes is < 1 or > 1440 ||
    cacheOptions.ReferenceLocalExpirationSeconds is < 1 or > 3600 ||
    cacheOptions.TimetableLocalExpirationSeconds is < 1 or > 3600 ||
    cacheOptions.AnalyticsLocalExpirationSeconds is < 1 or > 3600 ||
    cacheOptions.MaximumPayloadKilobytes is < 64 or > 16384 ||
    cacheOptions.ReferenceLocalExpirationSeconds >
        cacheOptions.ReferenceExpirationMinutes * 60 ||
    cacheOptions.TimetableLocalExpirationSeconds >
        cacheOptions.TimetableExpirationMinutes * 60 ||
    cacheOptions.AnalyticsLocalExpirationSeconds >
        cacheOptions.AnalyticsExpirationMinutes * 60 ||
    string.IsNullOrWhiteSpace(cacheOptions.KeyPrefix) ||
    cacheOptions.KeyPrefix.Length > 100)
{
    throw new InvalidOperationException(
        "Cache 缓存时间或 MaximumPayloadKilobytes 超出允许范围。");
}

if (!backgroundJobOptions.Transport.Equals(
        "InMemory",
        StringComparison.OrdinalIgnoreCase) &&
    !backgroundJobOptions.UsesRabbitMq)
{
    throw new InvalidOperationException(
        "BackgroundJobs:Transport 仅支持 InMemory 或 RabbitMq。");
}
if (backgroundJobOptions.PollIntervalMilliseconds is < 100 or > 30000 ||
    backgroundJobOptions.LeaseSeconds is < 30 or > 3600 ||
    backgroundJobOptions.PrefetchCount is < 1 or > 100 ||
    backgroundJobOptions.AutomaticScheduleConcurrency is < 1 or > 16 ||
    backgroundJobOptions.SchedulePublishConcurrency is < 1 or > 16 ||
    backgroundJobOptions.MakeupExamAutoConcurrency is < 1 or > 16 ||
    backgroundJobOptions.ExamArrangementConcurrency is < 1 or > 16 ||
    backgroundJobOptions.ExamSignInExportConcurrency is < 1 or > 16 ||
    backgroundJobOptions.ExamPublishConcurrency is < 1 or > 16 ||
    backgroundJobOptions.CourseGradeStatisticsRefreshConcurrency is < 1 or > 16 ||
    backgroundJobOptions.GraduationAuditCalculationConcurrency is < 1 or > 16 ||
    backgroundJobOptions.DegreeAwardCalculationConcurrency is < 1 or > 16 ||
    backgroundJobOptions.DormitoryAutomaticAllocationConcurrency is < 1 or > 16 ||
    backgroundJobOptions.DormitoryHygieneCalculationConcurrency is < 1 or > 16 ||
    backgroundJobOptions.ComprehensiveAssessmentCalculationConcurrency is < 1 or > 16 ||
    backgroundJobOptions.ProcessingAttemptLimit is < 1 or > 100 ||
    backgroundJobOptions.MaintenanceIntervalSeconds is < 10 or > 3600 ||
    backgroundJobOptions.CompletedRetentionDays is < 1 or > 3650 ||
    backgroundJobOptions.CleanupBatchSize is < 10 or > 5000 ||
    string.IsNullOrWhiteSpace(backgroundJobOptions.Exchange) ||
    string.IsNullOrWhiteSpace(backgroundJobOptions.QueuePrefix))
{
    throw new InvalidOperationException("BackgroundJobs 配置超出允许范围。");
}
if (backgroundJobOptions.UsesRabbitMq &&
    (string.IsNullOrWhiteSpace(rabbitMqOptions.HostName) ||
     rabbitMqOptions.Port is < 1 or > 65535 ||
     string.IsNullOrWhiteSpace(rabbitMqOptions.UserName) ||
     string.IsNullOrWhiteSpace(rabbitMqOptions.Password) ||
     string.IsNullOrWhiteSpace(rabbitMqOptions.VirtualHost)))
{
    throw new InvalidOperationException("RabbitMq 连接配置不完整。");
}

if (clickHouseAnalyticsOptions.Enabled &&
    (!Uri.TryCreate(clickHouseAnalyticsOptions.Endpoint, UriKind.Absolute, out var clickHouseEndpoint) ||
     clickHouseEndpoint.Scheme is not ("http" or "https") ||
     !clickHouseAnalyticsOptions.HasValidIdentifiers() ||
     string.IsNullOrWhiteSpace(clickHouseAnalyticsOptions.UserName) ||
     string.IsNullOrWhiteSpace(clickHouseAnalyticsOptions.Password) ||
     clickHouseAnalyticsOptions.SyncIntervalSeconds is < 10 or > 86400 ||
     clickHouseAnalyticsOptions.SourceLookbackDays is < 1 or > 3650 ||
     clickHouseAnalyticsOptions.BatchSize is < 1 or > 10000))
{
    throw new InvalidOperationException("ClickHouseAnalytics 配置无效。");
}
if (backgroundJobOptions.UsesRabbitMq &&
    !builder.Environment.IsDevelopment() &&
    (rabbitMqOptions.UserName.Equals("guest", StringComparison.OrdinalIgnoreCase) ||
     rabbitMqOptions.Password == "guest"))
{
    throw new InvalidOperationException(
        "生产环境启用 RabbitMQ 时不能使用默认 guest 凭据。");
}

if (string.IsNullOrWhiteSpace(operationsOptions.BackupDirectory) ||
    operationsOptions.BackupWarningHours is < 1 or > 8760 ||
    operationsOptions.ToolTimeoutMinutes is < 1 or > 240 ||
    operationsOptions.AuditRetentionDays is < 30 or > 3650 ||
    operationsOptions.AuditCleanupIntervalHours is < 1 or > 168 ||
    operationsOptions.AuditCleanupBatchSize is < 100 or > 10000 ||
    (clickHouseAnalyticsOptions.Enabled &&
     operationsOptions.AuditRetentionDays < clickHouseAnalyticsOptions.SourceLookbackDays) ||
    string.IsNullOrWhiteSpace(operationsOptions.MySqlDumpPath) ||
    string.IsNullOrWhiteSpace(operationsOptions.MySqlClientPath) ||
    operationsOptions.MySqlAdditionalArguments.Length > 20 ||
    operationsOptions.MySqlAdditionalArguments.Any(argument =>
        string.IsNullOrWhiteSpace(argument) ||
        argument.Length > 300 ||
        !argument.StartsWith("--", StringComparison.Ordinal)))
{
    throw new InvalidOperationException("Operations 运维与备份配置超出允许范围。");
}

builder.Services.AddSingleton(databaseOptions);
builder.Services.AddScoped<BusinessSettingsReader>();
builder.Services.AddSingleton<Jiaowu.Api.Infrastructure.Files.FilePreviewSessions>();
builder.Services.AddScoped<NotificationSettings>();
builder.Services.AddScoped(sp => sp.GetRequiredService<BusinessSettingsReader>().Brand());
builder.Services.AddSingleton(cacheOptions);
builder.Services.AddScoped(sp => sp.GetRequiredService<BusinessSettingsReader>().Document());
builder.Services.AddSingleton(backgroundJobOptions);
builder.Services.AddSingleton(operationsOptions);
builder.Services.AddSingleton(observabilityOptions);
if (!migrateOnly && !seedDemoData)
    builder.Services.AddJobTelemetryExport(observabilityOptions);
builder.Services.AddSingleton(performanceReportingOptions);
builder.Services.AddSingleton(clickHouseAnalyticsOptions);
builder.Services.AddSingleton(rabbitMqOptions);
builder.Services.AddSingleton<DatabaseCommandTelemetryInterceptor>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient("LicenseIssuance", client => client.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddHttpClient("Moodle", client => client.Timeout = TimeSpan.FromSeconds(45))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddScoped<MoodleCourseClient>();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<PerformanceReportService>((services, client) =>
{
    var reporting = services.GetRequiredService<PerformanceReportingOptions>();
    client.Timeout = TimeSpan.FromSeconds(reporting.TimeoutSeconds);
});
builder.Services.AddHttpClient<ClickHouseAnalyticsClient>((_, client) =>
{
    client.BaseAddress = new Uri(clickHouseAnalyticsOptions.Endpoint.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(30);
});
builder.Services.AddHttpClient<HolidayCnClient>(client =>
{
    client.BaseAddress = new Uri("https://cdn.jsdelivr.net/gh/NateScarlet/holiday-cn@master/");
    client.Timeout = TimeSpan.FromSeconds(15);
});
builder.Services.Configure<OfficialDocumentOptions>(
    builder.Configuration.GetSection(OfficialDocumentOptions.SectionName));
builder.Services.PostConfigure<OfficialDocumentOptions>(options =>
    options.InstitutionName = brandingOptions.InstitutionName);
AddStorageAndCache(builder, databaseOptions, cacheOptions);
var jwtOptions = AddIdentityServices(builder);
AddBusinessServices(builder, pluginOptions, backgroundJobOptions);
AddAccessPolicies(builder, jwtOptions, ssoOptions);
AddHttpPolicies(builder, trustedProxies);

var pluginStartup = PluginStartupLoader.LoadAndConfigure(
    builder.Services,
    builder.Configuration,
    builder.Environment,
    pluginOptions);
builder.Services.AddSingleton(pluginStartup.State);
builder.Services.AddJobHostedServices(jobRole, backgroundJobOptions.UsesRabbitMq);

var mvcBuilder = builder.Services.AddControllers()
    .AddDataAnnotationsLocalization()
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
pluginStartup.AddApplicationParts(mvcBuilder);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc(swaggerDocumentVersion, new OpenApiInfo
    {
        Title = $"{brandingOptions.ProductName} API",
        Version = swaggerDocumentVersion
    });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header
    });
    options.AddSecurityRequirement(_ => new OpenApiSecurityRequirement
    {
        [
            new OpenApiSecuritySchemeReference("Bearer", null, null)
        ] = []
    });
});

var app = builder.Build();

if (jobRole == JobHostRole.Worker && !migrateOnly && !seedDemoData)
{
    // The API owns database initialization. Never migrate or seed from the worker.
    await using (var scope = app.Services.CreateAsyncScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (!db.Database.IsSqlite() && (await db.Database.GetPendingMigrationsAsync()).Any())
            throw new InvalidOperationException("Apply pending database migrations before starting the worker.");
        if (!await db.BusinessSettings.AnyAsync() || !await db.NotificationSystemSettings.AnyAsync())
            throw new InvalidOperationException("Start the API to initialize settings before starting the worker.");
    }

    app.MapGet("/health/live", () => Results.Ok(new { Status = "healthy" })).AllowAnonymous();
    app.MapGet("/health/ready", CheckDatabaseHealthAsync).AllowAnonymous();
    app.MapGet("/health/messaging", CheckMessagingHealthAsync).AllowAnonymous();
    app.MapFallback("{**path}", () => Results.NotFound()).AllowAnonymous();
    await app.RunAsync($"http://127.0.0.1:{backgroundJobOptions.WorkerHealthPort}");
    return;
}

ConfigureApiPipeline(app, brandingOptions, swaggerDocumentVersion);

using (var scope = app.Services.CreateScope())
{
    await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>()
        .InitializeAsync(migrateOnly);

    if (!migrateOnly)
    {
        await scope.ServiceProvider.GetRequiredService<BusinessSettingsReader>().InitializeAsync();
        await scope.ServiceProvider.GetRequiredService<NotificationSettings>().InitializeAsync();
    }

    if (seedDemoData)
    {
        await scope.ServiceProvider.GetRequiredService<DemoDataSeeder>()
            .SeedAsync();
    }
}

if (migrateOnly || seedDemoData)
{
    return;
}

app.Run();

static bool IsHttpUrl(string value) =>
    Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
    uri.Scheme is "http" or "https";

public partial class Program;
