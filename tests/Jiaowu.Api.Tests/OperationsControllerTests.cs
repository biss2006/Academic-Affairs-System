using Jiaowu.Api.Modules.Operations.Contracts;
using Jiaowu.Api.Modules.Operations.Application.Queries;
using System.Globalization;
using System.Reflection;
using Jiaowu.Api.Contracts;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.BackgroundJobs;
using Jiaowu.Api.Infrastructure.Caching;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.Operations;
using Jiaowu.Api.Infrastructure.Observability;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jiaowu.Api.Tests;

public sealed class OperationsControllerTests
{
    [Fact]
    public void Controller_separates_operations_view_and_control_permissions()
    {
        var authorize = typeof(OperationsController)
            .GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        Assert.Equal(AppPermissions.OperationsView, authorize.Policy);

        foreach (var methodName in new[]
                 {
                     nameof(OperationsController.UpdateSwaggerSettings),
                     nameof(OperationsController.CreateBackup),
                     nameof(OperationsController.RecoverExpiredJobs),
                     nameof(OperationsController.RunRestoreDrill)
                 })
        {
            var method = typeof(OperationsController).GetMethod(methodName);
            var control = method?.GetCustomAttribute<AuthorizeAttribute>();
            Assert.NotNull(control);
            Assert.Equal(AppPermissions.OperationsManage, control.Policy);
        }
    }

    [Fact]
    public async Task Manual_recovery_preserves_live_leases_pending_delays_and_terminal_jobs()
    {
        var root = CreateTemporaryRoot();
        try
        {
            await using var fixture = await OperationsFixture.CreateAsync(root);
            var db = fixture.Db;
            var rows = Enum.GetValues<BackgroundJobOutboxState>().Select(state =>
                new BackgroundJobOutboxMessage
                {
                    JobKind = BackgroundJobKind.ExamPublish, JobId = Guid.NewGuid(), State = state,
                    ProcessingToken = Guid.NewGuid(), ProcessingAttempts = 3,
                    LeaseExpiresAt = DateTime.UtcNow.AddMinutes(state == BackgroundJobOutboxState.Pending ? 1 : -1)
                }).ToList();
            var active = BackgroundJobOutboxMessage.Create(BackgroundJobKind.SchedulePublish, Guid.NewGuid());
            active.State = BackgroundJobOutboxState.Processing;
            active.LeaseExpiresAt = DateTime.UtcNow.AddMinutes(5);
            active.ProcessingToken = Guid.NewGuid();
            db.AddRange(rows);
            db.Add(active);
            await db.SaveChangesAsync();

            async Task<int> Recover() => Assert.IsType<int>(Assert.IsType<OkObjectResult>(
                (await fixture.Controller.RecoverExpiredJobs(default)).Result).Value);
            Assert.Equal(2, await Recover());
            Assert.Equal(0, await Recover());
            var stored = await db.BackgroundJobOutboxMessages.AsNoTracking().ToDictionaryAsync(x => x.Id);
            Assert.Equal(active.ProcessingToken, stored[active.Id].ProcessingToken);
            foreach (var row in rows)
            {
                var actual = stored[row.Id];
                Assert.Equal(3, actual.ProcessingAttempts);
                if (row.State is BackgroundJobOutboxState.Publishing or BackgroundJobOutboxState.Processing)
                {
                    Assert.Equal(BackgroundJobOutboxState.Pending, actual.State);
                    Assert.Null(actual.ProcessingToken);
                    Assert.Null(actual.LeaseExpiresAt);
                }
                else
                {
                    Assert.Equal(row.State, actual.State);
                    Assert.Equal(row.LeaseExpiresAt, actual.LeaseExpiresAt);
                }
            }
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    [Fact]
    public async Task Swagger_documentation_is_closed_by_default_and_can_be_enabled()
    {
        var root = CreateTemporaryRoot();
        try
        {
            await using var fixture = await OperationsFixture.CreateAsync(root);

            var initial = await fixture.Controller.GetSwaggerSettings(
                CancellationToken.None);
            var initialSettings = Assert.IsType<SwaggerDocumentationSettings>(
                Assert.IsType<OkObjectResult>(initial.Result).Value);
            Assert.False(initialSettings.IsEnabled);

            var updated = await fixture.Controller.UpdateSwaggerSettings(
                new UpdateSwaggerDocumentationSettings(true),
                CancellationToken.None);
            var updatedSettings = Assert.IsType<SwaggerDocumentationSettings>(
                Assert.IsType<OkObjectResult>(updated.Result).Value);
            Assert.True(updatedSettings.IsEnabled);

            var persisted = await fixture.Controller.GetSwaggerSettings(
                CancellationToken.None);
            var persistedSettings = Assert.IsType<SwaggerDocumentationSettings>(
                Assert.IsType<OkObjectResult>(persisted.Result).Value);
            Assert.True(persistedSettings.IsEnabled);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    [Fact]
    public async Task Audit_and_failed_job_queries_return_operational_records()
    {
        var root = CreateTemporaryRoot();
        try
        {
            await using var fixture = await OperationsFixture.CreateAsync(root);
            var term = new AcademicTerm
            {
                Code = "OPS-TERM",
                Name = "运维测试学期",
                AcademicYear = "2026-2027",
                Season = TermSeason.Autumn,
                StartDate = new DateOnly(2026, 9, 1),
                EndDate = new DateOnly(2027, 1, 15)
            };
            var plan = new SchedulePlan
            {
                AcademicTerm = term,
                Name = "恢复演练排课方案",
                Version = "V1"
            };
            var job = new AutomaticScheduleJob
            {
                SchedulePlan = plan,
                Status = AutomaticScheduleJobStatus.Failed,
                ErrorMessage = "排课求解器未找到可行解。",
                CompletedAt = DateTime.UtcNow
            };
            var outbox = BackgroundJobOutboxMessage.Create(
                BackgroundJobKind.AutomaticSchedule,
                job.Id);
            outbox.State = BackgroundJobOutboxState.Completed;
            outbox.ProcessingAttempts = 3;
            var graduationAudit = new GraduationAuditBatch
            {
                Name = "2026 届毕业审核",
                GraduationYear = 2026,
                EnrollmentYear = 2022,
                CalculationStatus = AuditCalculationStatus.Failed,
                CalculationError = "培养方案数据不完整。"
            };
            var graduationOutbox = BackgroundJobOutboxMessage.Create(
                BackgroundJobKind.GraduationAuditCalculation,
                graduationAudit.Id);
            graduationOutbox.State = BackgroundJobOutboxState.Completed;
            graduationOutbox.ProcessingAttempts = 2;
            fixture.Db.AuditLogs.Add(new AuditLog
            {
                UserName = "root",
                Method = "POST",
                Path = "/api/schedules",
                StatusCode = 500,
                IpAddress = "127.0.0.1"
            });
            fixture.Db.AddRange(
                term,
                plan,
                job,
                outbox,
                graduationAudit,
                graduationOutbox);
            await fixture.Db.SaveChangesAsync();

            var auditAction = await fixture.Controller.GetAuditLogs(
                cancellationToken: CancellationToken.None);
            var auditResult = Assert.IsType<OkObjectResult>(auditAction.Result);
            var auditPage = Assert.IsType<PagedResult<AuditLogItem>>(auditResult.Value);
            Assert.Single(auditPage.Items);
            Assert.Equal(500, auditPage.Items.Single().StatusCode);

            var jobsAction = await fixture.Controller.GetFailedJobs(
                cancellationToken: CancellationToken.None);
            var jobsResult = Assert.IsType<OkObjectResult>(jobsAction.Result);
            var jobsPage =
                Assert.IsType<PagedResult<FailedBackgroundJobItem>>(jobsResult.Value);
            Assert.Equal(2, jobsPage.Total);
            var scheduleFailure = Assert.Single(
                jobsPage.Items,
                x => x.Kind == "AutomaticSchedule");
            Assert.Equal(3, scheduleFailure.ProcessingAttempts);
            Assert.Contains("可行解", scheduleFailure.ErrorMessage);
            var graduationFailure = Assert.Single(
                jobsPage.Items,
                x => x.Kind == "GraduationAuditCalculation");
            Assert.Equal(2, graduationFailure.ProcessingAttempts);
            Assert.Contains("培养方案", graduationFailure.ErrorMessage);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    [Fact]
    public void MySql_translates_combined_failure_page_without_connecting()
    {
        using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseMySQL("Server=localhost;Database=design;").Options);
        var queries = new FailedJobQueries(db);
        var now = DateTime.UtcNow;
        var sql = queries.Page(null, now.AddDays(-7), now, 2, 20).ToQueryString();
        Assert.Equal(Enum.GetValues<BackgroundJobKind>().Length - 1, sql.Split("UNION ALL").Length - 1);
        Assert.Contains("ORDER BY", sql);
        Assert.Contains("LIMIT", sql);
        Assert.Contains("OFFSET", sql);
        var single = queries.Page(BackgroundJobKind.ExamArrangement, now.AddDays(-7), null, 1, 10).ToQueryString();
        Assert.DoesNotContain("UNION ALL", single);
        Assert.Null(FailedJobQueries.ParseKind("1"));
        Assert.Null(FailedJobQueries.ParseKind("AutomaticSchedule, SchedulePublish"));
    }

    [Fact]
    public async Task Failure_pages_and_summary_share_filters_and_order_by_completion_or_creation()
    {
        var root = CreateTemporaryRoot();
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            await using var fixture = await OperationsFixture.CreateAsync(root);
            var now = DateTime.UtcNow.AddHours(-1);
            var plan = new SchedulePlan
            {
                Name = "Test", Version = "V1",
                AcademicTerm = new AcademicTerm { Code = "TEST", Name = "Test", AcademicYear = "2026" }
            };
            AutomaticScheduleJob Job(int hours) => new()
            {
                SchedulePlan = plan, CreatedAt = now.AddHours(hours),
                Status = AutomaticScheduleJobStatus.Failed
            };
            var older = Job(-5);
            var latest = Job(-6);
            latest.CompletedAt = now;
            var middle = new GraduationAuditBatch
            {
                Name = "Test", CreatedAt = now, GraduationYear = 2026, EnrollmentYear = 2022,
                CalculationStatus = AuditCalculationStatus.Failed
            };
            fixture.Db.AddRange(older, latest, middle, Job(-900));
            await fixture.Db.SaveChangesAsync();
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
            foreach (var (page, id) in new[] { (1, latest.Id), (2, middle.Id), (3, older.Id) })
            {
                var action = await fixture.Controller.GetFailedJobs(page: page, pageSize: 1);
                var result = Assert.IsType<PagedResult<FailedBackgroundJobItem>>(Assert.IsType<OkObjectResult>(action.Result).Value);
                Assert.Equal(3, result.Total);
                Assert.Equal(id, Assert.Single(result.Items).Id);
            }

            var summaryAction = await fixture.Controller.GetSummary(default);
            var summary = Assert.IsType<OperationsSummary>(Assert.IsType<OkObjectResult>(summaryAction.Result).Value);
            Assert.Equal(3, summary.Counters.FailedJobs7Days);
            Assert.Contains(summary.Alerts, x => x.Title == "3 background jobs failed in the last 7 days");
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
            DeleteTemporaryRoot(root);
        }
    }

    [Theory]
    [InlineData("AutomaticSchedule")]
    [InlineData("SchedulePublish")]
    [InlineData("MakeupExamAuto")]
    [InlineData("ExamArrangement")]
    [InlineData("ExamSignInExport")]
    [InlineData("ExamPublish")]
    [InlineData("CourseGradeStatisticsRefresh")]
    [InlineData("GraduationAuditCalculation")]
    [InlineData("DegreeAwardCalculation")]
    [InlineData("DormitoryAutomaticAllocation")]
    [InlineData("DormitoryHygieneCalculation")]
    [InlineData("ComprehensiveAssessmentCalculation")]
    public async Task Failed_job_query_accepts_every_registered_job_kind(string kind)
    {
        var root = CreateTemporaryRoot();
        try
        {
            await using var fixture = await OperationsFixture.CreateAsync(root);

            var action = await fixture.Controller.GetFailedJobs(
                kind: kind,
                cancellationToken: CancellationToken.None);

            var result = Assert.IsType<OkObjectResult>(action.Result);
            var page = Assert.IsType<PagedResult<FailedBackgroundJobItem>>(
                result.Value);
            Assert.Empty(page.Items);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    [Fact]
    public async Task Sqlite_backup_can_be_verified_in_an_isolated_restore_drill()
    {
        var root = CreateTemporaryRoot();
        try
        {
            await using var fixture = await OperationsFixture.CreateAsync(root);
            fixture.Db.AuditLogs.Add(new AuditLog
            {
                UserName = "backup-test",
                Method = "POST",
                Path = "/api/test",
                StatusCode = 204
            });
            await fixture.Db.SaveChangesAsync();

            var artifact = await fixture.Backups.CreateAsync(
                "自动化测试",
                CancellationToken.None);
            var result = await fixture.Backups.RunRestoreDrillAsync(
                artifact.Id,
                CancellationToken.None);
            var listed = await fixture.Backups.ListAsync(CancellationToken.None);

            Assert.True(File.Exists(Path.Combine(
                root,
                "backups",
                artifact.FileName)));
            Assert.Equal(64, artifact.Sha256.Length);
            Assert.True(result.Succeeded, result.Detail);
            Assert.True(result.TableCount > 0);
            Assert.True(Assert.Single(listed).LastDrillSucceeded);
        }
        finally
        {
            DeleteTemporaryRoot(root);
        }
    }

    private static string CreateTemporaryRoot()
    {
        var root = Path.Combine(
            Path.GetTempPath(),
            $"jiaowu-operations-{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        return root;
    }

    private static void DeleteTemporaryRoot(string root)
    {
        var resolved = Path.GetFullPath(root);
        var temporary = Path.GetFullPath(Path.GetTempPath());
        Assert.StartsWith(temporary, resolved, StringComparison.OrdinalIgnoreCase);
        if (Directory.Exists(resolved))
            Directory.Delete(resolved, recursive: true);
    }

    private sealed class OperationsFixture : IAsyncDisposable
    {
        private readonly ServiceProvider provider;

        private OperationsFixture(
            ServiceProvider provider,
            AppDbContext db,
            OperationsController controller,
            DatabaseBackupService backups)
        {
            this.provider = provider;
            Db = db;
            Controller = controller;
            Backups = backups;
        }

        public AppDbContext Db { get; }
        public OperationsController Controller { get; }
        public DatabaseBackupService Backups { get; }

        public static async Task<OperationsFixture> CreateAsync(string root)
        {
            var databasePath = Path.Combine(root, "source.sqlite");
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:SQLite"] =
                        $"Data Source={databasePath};Pooling=False"
                })
                .Build();
            var databaseOptions = new DatabaseOptions { Provider = "SQLite" };
            var cacheOptions = new AppCacheOptions();
            var operationsOptions = new OperationsOptions
            {
                BackupDirectory = "backups"
            };
            var dbContextOptions = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(configuration.GetConnectionString("SQLite"))
                .Options;
            var db = new AppDbContext(dbContextOptions);
            await db.Database.EnsureCreatedAsync();

            var services = new ServiceCollection()
                .AddLogging()
                .AddMemoryCache()
                .BuildServiceProvider();
            var logger = services.GetRequiredService<
                ILogger<DatabaseBackupService>>();
            var environment = new TestHostEnvironment
            {
                ContentRootPath = root
            };
            var transport = new InMemoryBackgroundJobTransport();
            var monitoring = new BackgroundJobMonitoringService(db);
            var health = new OperationalHealthService(
                db,
                services,
                transport,
                monitoring,
                databaseOptions,
                cacheOptions,
                configuration);
            var backups = new DatabaseBackupService(
                databaseOptions,
                operationsOptions,
                configuration,
                environment,
                logger);
            var performance = new PerformanceReportService(
                new HttpClient(),
                services.GetRequiredService<
                    Microsoft.Extensions.Caching.Memory.IMemoryCache>(),
                new PerformanceReportingOptions(),
                new ObservabilityOptions(),
                services.GetRequiredService<
                    ILogger<PerformanceReportService>>());
            var controller = new OperationsController(
                db,
                health,
                backups,
                performance,
                operationsOptions);
            return new OperationsFixture(services, db, controller, backups);
        }

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            await provider.DisposeAsync();
        }
    }

    private sealed class TestHostEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "Jiaowu.Api.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public string EnvironmentName { get; set; } = Environments.Development;
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } =
            new NullFileProvider();
    }
}
