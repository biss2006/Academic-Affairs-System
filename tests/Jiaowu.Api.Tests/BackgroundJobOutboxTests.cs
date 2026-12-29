using Jiaowu.Api.Modules.Dormitories.Contracts;
using System.Diagnostics;
using System.Text.Json;
using Jiaowu.Api.Controllers;
using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Jiaowu.Api.Infrastructure.Auth;
using Jiaowu.Api.Infrastructure.BackgroundJobs;
using Jiaowu.Api.Infrastructure.Dormitories;
using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Jiaowu.Api.Tests;

public sealed class BackgroundJobOutboxTests
{
    [Fact]
    public void Trace_context_survives_json_and_legacy_or_invalid_parents_do_not_block_consumption()
    {
        using var telemetry = new BackgroundJobTelemetry();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source == telemetry.Activities,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded
        };
        ActivitySource.AddActivityListener(listener);
        var original = new BackgroundJobEnvelope(Guid.NewGuid(), BackgroundJobKind.ExamPublish, Guid.NewGuid());
        var legacy = JsonSerializer.Serialize(original);
        Assert.DoesNotContain("TraceParent", legacy);
        using var producer = telemetry.StartPublish(original, true);
        Assert.NotNull(producer);
        var payload = JsonSerializer.Serialize(original with { TraceParent = producer.Id });
        producer.Stop();
        var received = JsonSerializer.Deserialize<BackgroundJobEnvelope>(payload);
        Assert.NotNull(received);
        using (var consumer = telemetry.StartProcessing(received, true))
        {
            Assert.NotNull(consumer);
            Assert.Equal(ActivityKind.Consumer, consumer.Kind);
            Assert.Equal(producer.TraceId, consumer.TraceId);
            Assert.Equal(producer.SpanId, consumer.ParentSpanId);
            Assert.Equal("rabbitmq", consumer.GetTagItem("messaging.backend"));
            BackgroundJobTelemetry.Finish(consumer, "retry", error: true);
            Assert.Equal(ActivityStatusCode.Error, consumer.Status);
            Assert.Equal("retry", consumer.GetTagItem("job.outcome"));
        }

        Assert.Equal(original, JsonSerializer.Deserialize<BackgroundJobEnvelope>(legacy));
        foreach (var invalid in new[] { null, "00-" + new string('z', 52), new string('x', 1000) })
        {
            using var consumer = telemetry.StartProcessing(original with { TraceParent = invalid }, false);
            Assert.NotNull(consumer);
            Assert.NotEqual(producer.SpanId, consumer.ParentSpanId);
        }
    }

    [Fact]
    public async Task In_memory_transport_keeps_job_types_on_independent_channels()
    {
        var transport = new InMemoryBackgroundJobTransport();
        var automatic = new BackgroundJobEnvelope(
            Guid.NewGuid(),
            BackgroundJobKind.AutomaticSchedule,
            Guid.NewGuid());
        var publish = new BackgroundJobEnvelope(
            Guid.NewGuid(),
            BackgroundJobKind.SchedulePublish,
            Guid.NewGuid());
        await transport.PublishAsync(automatic, CancellationToken.None);
        await transport.PublishAsync(publish, CancellationToken.None);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        await using var automaticReader = transport
            .ReadAllAsync(BackgroundJobKind.AutomaticSchedule, timeout.Token)
            .GetAsyncEnumerator(timeout.Token);
        await using var publishReader = transport
            .ReadAllAsync(BackgroundJobKind.SchedulePublish, timeout.Token)
            .GetAsyncEnumerator(timeout.Token);

        Assert.True(await automaticReader.MoveNextAsync());
        Assert.Equal(automatic, automaticReader.Current);
        Assert.True(await publishReader.MoveNextAsync());
        Assert.Equal(publish, publishReader.Current);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Recovery_requeues_expired_leases_and_restores_missing_draft_jobs_once(bool durable)
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var provider = new ServiceCollection()
            .AddDbContext<AppDbContext>(options => options.UseSqlite(connection))
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        var audit = new GraduationAuditBatch { Name = "audit", CalculationStatus = AuditCalculationStatus.Queued };
        var award = new DegreeAwardBatch { Name = "award", DegreeName = "BSc", CalculationStatus = AuditCalculationStatus.Running };
        var published = new GraduationAuditBatch { Name = "done", Status = GraduationAuditBatchStatus.Published,
            CalculationStatus = AuditCalculationStatus.Running };
        BackgroundJobOutboxMessage Lease(BackgroundJobOutboxState state, int minutes) =>
            new() { JobKind = BackgroundJobKind.SchedulePublish, JobId = Guid.NewGuid(),
                State = state, ProcessingToken = Guid.NewGuid(), LeaseExpiresAt = DateTime.UtcNow.AddMinutes(minutes) };

        var active = Lease(BackgroundJobOutboxState.Processing, 10);
        var sending = Lease(BackgroundJobOutboxState.Publishing, -10);
        var running = Lease(BackgroundJobOutboxState.Processing, -10);
        var sent = BackgroundJobOutboxMessage.Create(BackgroundJobKind.SchedulePublish, Guid.NewGuid());
        sent.State = BackgroundJobOutboxState.Published;
        db.AddRange(audit, award, published, active, sending, running, sent);
        await db.SaveChangesAsync();

        using var telemetry = new BackgroundJobTelemetry();
        using var publisher = new BackgroundJobOutboxPublisher(
            provider.GetRequiredService<IServiceScopeFactory>(), new RecoveryTransport(durable),
            new BackgroundJobOptions(), telemetry,
            Microsoft.Extensions.Logging.Abstractions.NullLogger<BackgroundJobOutboxPublisher>.Instance);
        await publisher.PrepareForStartupAsync(default);
        await publisher.PrepareForStartupAsync(default);
        await publisher.RecoverExpiredProcessingAsync(default);

        var rows = await db.BackgroundJobOutboxMessages.AsNoTracking().ToDictionaryAsync(x => x.Id);
        Assert.Equal(6, rows.Count);
        Assert.Contains(rows.Values, x => x.JobId == audit.Id && x.JobKind == BackgroundJobKind.GraduationAuditCalculation);
        Assert.Contains(rows.Values, x => x.JobId == award.Id && x.JobKind == BackgroundJobKind.DegreeAwardCalculation);
        Assert.Equal(active.ProcessingToken, rows[active.Id].ProcessingToken);
        Assert.Equal(durable ? BackgroundJobOutboxState.Published : BackgroundJobOutboxState.Pending, rows[sent.Id].State);
        foreach (var row in new[] { rows[sending.Id], rows[running.Id] })
        {
            Assert.Equal(BackgroundJobOutboxState.Pending, row.State);
            Assert.Null(row.ProcessingToken);
            Assert.Null(row.LeaseExpiresAt);
        }
    }

    private sealed class RecoveryTransport(bool durable) : IBackgroundJobTransport
    {
        public bool IsDurable => durable;
        public ValueTask PublishAsync(BackgroundJobEnvelope message, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<bool> CheckHealthAsync(CancellationToken cancellationToken) => Task.FromResult(true);
    }

    [Fact]
    public async Task Publisher_recovers_pending_message_and_cleans_old_completion()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"jiaowu-outbox-{Guid.NewGuid():N}.sqlite");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlite($"Data Source={databasePath};Pooling=False"));
        var options = new BackgroundJobOptions
        {
            PollIntervalMilliseconds = 100,
            CompletedRetentionDays = 1,
            CleanupBatchSize = 10
        };
        services.AddSingleton(options);
        services.AddSingleton<InMemoryBackgroundJobTransport>();
        services.AddSingleton<IBackgroundJobTransport>(provider =>
            provider.GetRequiredService<InMemoryBackgroundJobTransport>());
        services.AddSingleton<BackgroundJobTelemetry>();
        services.AddSingleton<BackgroundJobOutboxPublisher>();
        var provider = services.BuildServiceProvider();

        try
        {
            Guid jobId;
            Guid oldCompletedOutboxId;
            await using (var scope = provider.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await db.Database.EnsureCreatedAsync();
                var term = new AcademicTerm
                {
                    Code = "RECOVERY",
                    Name = "补投测试学期",
                    AcademicYear = "2026-2027",
                    Season = TermSeason.Autumn,
                    StartDate = new DateOnly(2026, 9, 1),
                    EndDate = new DateOnly(2027, 1, 15)
                };
                var plan = new SchedulePlan
                {
                    AcademicTerm = term,
                    Name = "补投测试排课",
                    Version = "V1"
                };
                var job = new AutomaticScheduleJob
                {
                    SchedulePlan = plan,
                    ActiveSchedulePlanId = plan.Id
                };
                var oldCompletedOutbox = BackgroundJobOutboxMessage.Create(
                    BackgroundJobKind.SchedulePublish,
                    Guid.NewGuid());
                oldCompletedOutbox.State = BackgroundJobOutboxState.Completed;
                oldCompletedOutbox.CompletedAt = DateTime.UtcNow.AddDays(-2);
                oldCompletedOutboxId = oldCompletedOutbox.Id;
                jobId = job.Id;
                db.AddRange(term, plan, job, oldCompletedOutbox);
                await db.SaveChangesAsync();
            }

            var publisher = provider.GetRequiredService<BackgroundJobOutboxPublisher>();
            var telemetry = provider.GetRequiredService<BackgroundJobTelemetry>();
            using var listener = new ActivityListener
            {
                ShouldListenTo = source => source == telemetry.Activities,
                Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData
            };
            ActivitySource.AddActivityListener(listener);
            await publisher.StartAsync(CancellationToken.None);
            try
            {
                var published = false;
                for (var attempt = 0; attempt < 50 && !published; attempt++)
                {
                    await Task.Delay(50);
                    await using var scope = provider.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                    published = await db.BackgroundJobOutboxMessages.AsNoTracking()
                        .AnyAsync(x =>
                            x.JobId == jobId &&
                            x.JobKind == BackgroundJobKind.AutomaticSchedule &&
                            x.State == BackgroundJobOutboxState.Published) &&
                        !await db.BackgroundJobOutboxMessages.AsNoTracking()
                            .AnyAsync(x => x.Id == oldCompletedOutboxId);
                }

                Assert.True(published);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await using var reader = provider.GetRequiredService<InMemoryBackgroundJobTransport>()
                    .ReadAllAsync(BackgroundJobKind.AutomaticSchedule, timeout.Token).GetAsyncEnumerator(timeout.Token);
                Assert.True(await reader.MoveNextAsync());
                Assert.True(ActivityContext.TryParse(reader.Current.TraceParent, null, out _));
            }
            finally
            {
                await publisher.StopAsync(CancellationToken.None);
            }
        }
        finally
        {
            await provider.DisposeAsync();
            File.Delete(databasePath);
        }
    }

    [Fact]
    public async Task Failed_delivery_defers_only_the_failed_row_and_retries_after_its_deadline()
    {
        await using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using var provider = new ServiceCollection().AddLogging()
            .AddDbContext<AppDbContext>(options => options.UseSqlite(connection))
            .AddSingleton(new BackgroundJobOptions())
            .AddSingleton<IBackgroundJobTransport>(new RecoveryTransport(true))
            .AddSingleton<BackgroundJobTelemetry>()
            .AddSingleton<BackgroundJobRunner>()
            .AddSingleton<BackgroundJobOutboxPublisher>()
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.Database.EnsureCreatedAsync();
        var monitor = new BackgroundJobMonitoringService(db);
        Assert.Null((await monitor.GetSnapshotAsync(default)).OldestUnfinishedAt);
        var first = BackgroundJobOutboxMessage.Create(BackgroundJobKind.ExamPublish, Guid.NewGuid());
        first.CreatedAt = DateTime.UtcNow.AddMinutes(-1);
        first.PublishAttempts = 5;
        var second = BackgroundJobOutboxMessage.Create(BackgroundJobKind.SchedulePublish, Guid.NewGuid());
        db.AddRange(first, second);
        await db.SaveChangesAsync();

        var publisher = provider.GetRequiredService<BackgroundJobOutboxPublisher>();
        var claim = await publisher.ClaimNextAsync(default);
        Assert.True(claim.HasValue);
        var (message, token, attempt) = claim.Value;
        Assert.Equal(first.Id, message.OutboxMessageId);
        Assert.Equal(6, attempt);
        var start = DateTime.UtcNow;
        await Assert.ThrowsAsync<NotSupportedException>(() => publisher.PublishClaimedAsync(message, token, attempt, default));
        var snapshot = await monitor.GetSnapshotAsync(default);
        Assert.Equal(2, snapshot.Pending);
        Assert.Equal(1, snapshot.DeferredPending);
        Assert.Equal(0, snapshot.ExpiredLeases);
        Assert.NotNull(snapshot.NextRetryAt);
        Assert.True(snapshot.NextRetryAt >= start.AddSeconds(60));
        Assert.Equal(DateTimeKind.Utc, snapshot.NextRetryAt.Value.Kind);
        var runner = provider.GetRequiredService<BackgroundJobRunner>();
        Assert.Equal(BackgroundJobRunOutcome.Retry, (await runner.RunAsync(message, default)).Outcome);
        Assert.Equal(second.Id, (await publisher.ClaimNextAsync(default))?.Message.OutboxMessageId);
        Assert.Null(await publisher.ClaimNextAsync(default));
        await db.BackgroundJobOutboxMessages.Where(x => x.Id == first.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.LeaseExpiresAt, start.AddSeconds(-1)));
        var retry = await publisher.ClaimNextAsync(default);
        Assert.Equal(first.Id, retry?.Message.OutboxMessageId);
        Assert.Equal(7, retry?.Attempt);
        Assert.Equal(0, await db.BackgroundJobOutboxMessages.Where(x => x.Id == first.Id)
            .Select(x => x.ProcessingAttempts).SingleAsync());
    }

    [Fact]
    public async Task Monitoring_snapshot_reports_backlog_and_expired_leases()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"jiaowu-monitoring-{Guid.NewGuid():N}.sqlite");
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite($"Data Source={databasePath};Pooling=False")
            .Options;

        try
        {
            await using var db = new AppDbContext(options);
            await db.Database.EnsureCreatedAsync();
            var pending = BackgroundJobOutboxMessage.Create(
                BackgroundJobKind.AutomaticSchedule,
                Guid.NewGuid());
            pending.CreatedAt = DateTime.UtcNow.AddMinutes(-2);
            var processing = BackgroundJobOutboxMessage.Create(
                BackgroundJobKind.MakeupExamAuto,
                Guid.NewGuid());
            processing.State = BackgroundJobOutboxState.Processing;
            processing.LeaseExpiresAt = DateTime.UtcNow.AddMinutes(-1);
            db.AddRange(pending, processing);
            await db.SaveChangesAsync();

            var snapshot = await new BackgroundJobMonitoringService(db)
                .GetSnapshotAsync(CancellationToken.None);

            Assert.Equal(1, snapshot.Pending);
            Assert.Equal(1, snapshot.Processing);
            Assert.Equal(1, snapshot.ExpiredLeases);
            Assert.NotNull(snapshot.OldestUnfinishedAt);
            Assert.True(snapshot.OldestUnfinishedAgeSeconds >= 100);
        }
        finally
        {
            File.Delete(databasePath);
        }
    }

    [Fact]
    public async Task Runner_stops_after_retry_limit_and_ignores_duplicate_delivery()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"jiaowu-runner-{Guid.NewGuid():N}.sqlite");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlite($"Data Source={databasePath};Pooling=False"));
        services.AddScoped<Jiaowu.Api.Modules.Scheduling.Application.Commands.AutomaticScheduleGenerator>();
        services.AddScoped<Jiaowu.Api.Modules.Scheduling.Application.Commands.AutomaticScheduleJobProcessor>();
        services.AddSingleton(new BackgroundJobOptions());
        services.AddSingleton<InMemoryBackgroundJobTransport>();
        services.AddSingleton<IBackgroundJobTransport>(provider =>
            provider.GetRequiredService<InMemoryBackgroundJobTransport>());
        services.AddSingleton<BackgroundJobTelemetry>();
        services.AddSingleton<BackgroundJobRunner>();
        var provider = services.BuildServiceProvider();

        try
        {
            BackgroundJobEnvelope envelope;
            await using (var scope = provider.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await db.Database.EnsureCreatedAsync();
                var term = new AcademicTerm
                {
                    Code = "OUTBOX",
                    Name = "消息测试学期",
                    AcademicYear = "2026-2027",
                    Season = TermSeason.Autumn,
                    StartDate = new DateOnly(2026, 9, 1),
                    EndDate = new DateOnly(2027, 1, 15)
                };
                var plan = new SchedulePlan
                {
                    AcademicTerm = term,
                    Name = "消息测试排课",
                    Version = "V1"
                };
                var job = new AutomaticScheduleJob
                {
                    SchedulePlan = plan,
                    ActiveSchedulePlanId = plan.Id,
                    Status = AutomaticScheduleJobStatus.Queued
                };
                var outbox = BackgroundJobOutboxMessage.Create(
                    BackgroundJobKind.AutomaticSchedule,
                    job.Id);
                outbox.State = BackgroundJobOutboxState.Published;
                outbox.ProcessingAttempts = 5;
                outbox.LastError = "原始处理错误";
                db.AddRange(term, plan, job, outbox);
                await db.SaveChangesAsync();
                envelope = new BackgroundJobEnvelope(
                    outbox.Id,
                    outbox.JobKind,
                    outbox.JobId);
            }

            var runner = provider.GetRequiredService<BackgroundJobRunner>();
            var first = await runner.RunAsync(envelope, CancellationToken.None);
            var duplicate = await runner.RunAsync(envelope, CancellationToken.None);

            Assert.Equal(BackgroundJobRunOutcome.Completed, first.Outcome);
            Assert.Equal(BackgroundJobRunOutcome.Completed, duplicate.Outcome);
            await using var assertScope = provider.CreateAsyncScope();
            var assertDb = assertScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var persistedOutbox =
                await assertDb.BackgroundJobOutboxMessages.SingleAsync();
            Assert.Equal(BackgroundJobOutboxState.Completed, persistedOutbox.State);
            Assert.NotNull(persistedOutbox.CompletedAt);
            Assert.Null(persistedOutbox.ProcessingToken);
            Assert.Null(persistedOutbox.LeaseExpiresAt);
            Assert.Equal(6, persistedOutbox.ProcessingAttempts);
            Assert.Equal("原始处理错误", persistedOutbox.LastError);
            var persistedJob = await assertDb.AutomaticScheduleJobs.SingleAsync();
            Assert.Equal(AutomaticScheduleJobStatus.Failed, persistedJob.Status);
            Assert.Null(persistedJob.ActiveSchedulePlanId);
            Assert.Contains("超过 5 次", persistedJob.ErrorMessage);
        }
        finally
        {
            await provider.DisposeAsync();
            File.Delete(databasePath);
        }
    }

    [Fact]
    public async Task Runner_marks_exam_sign_in_export_failed_after_retry_limit()
    {
        var databasePath = Path.Combine(
            Path.GetTempPath(),
            $"jiaowu-sign-in-export-runner-{Guid.NewGuid():N}.sqlite");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlite($"Data Source={databasePath};Pooling=False"));
        services.AddSingleton(new BackgroundJobOptions());
        services.AddSingleton<InMemoryBackgroundJobTransport>();
        services.AddSingleton<IBackgroundJobTransport>(provider =>
            provider.GetRequiredService<InMemoryBackgroundJobTransport>());
        services.AddSingleton<BackgroundJobTelemetry>();
        services.AddSingleton<BackgroundJobRunner>();
        var provider = services.BuildServiceProvider();

        try
        {
            BackgroundJobEnvelope envelope;
            await using (var scope = provider.CreateAsyncScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                await db.Database.EnsureCreatedAsync();
                var job = new ExamSignInExportJob
                {
                    PlanId = Guid.NewGuid(),
                    Status = ExamSignInExportJobStatus.Queued
                };
                var outbox = BackgroundJobOutboxMessage.Create(
                    BackgroundJobKind.ExamSignInExport,
                    job.Id);
                outbox.State = BackgroundJobOutboxState.Published;
                outbox.ProcessingAttempts = 5;
                db.AddRange(job, outbox);
                await db.SaveChangesAsync();
                envelope = new BackgroundJobEnvelope(
                    outbox.Id,
                    outbox.JobKind,
                    outbox.JobId);
            }

            var result = await provider.GetRequiredService<BackgroundJobRunner>()
                .RunAsync(envelope, CancellationToken.None);

            Assert.Equal(BackgroundJobRunOutcome.Completed, result.Outcome);
            await using var assertScope = provider.CreateAsyncScope();
            var assertDb = assertScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var persistedJob = await assertDb.ExamSignInExportJobs.SingleAsync();
            Assert.Equal(ExamSignInExportJobStatus.Failed, persistedJob.Status);
            Assert.Equal("Exams.Job.Stopped", persistedJob.CurrentStep);
            Assert.Contains("超过 5 次", persistedJob.ErrorMessage);
            Assert.NotNull(persistedJob.CompletedAt);
            Assert.Equal(
                BackgroundJobOutboxState.Completed,
                (await assertDb.BackgroundJobOutboxMessages.SingleAsync()).State);
        }
        finally
        {
            await provider.DisposeAsync();
            File.Delete(databasePath);
        }
    }

    [Fact]
    public async Task Runner_processes_dormitory_allocation_preview_job()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"jiaowu-dorm-job-{Guid.NewGuid():N}.sqlite");
        var managerId = Guid.NewGuid();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(options => options.UseSqlite($"Data Source={databasePath};Pooling=False"));
        services.AddSingleton<ICurrentUserDataScope>(new FixedScope(managerId));
        services.AddSingleton(new BackgroundJobOptions());
        services.AddSingleton<InMemoryBackgroundJobTransport>();
        services.AddSingleton<IBackgroundJobTransport>(provider => provider.GetRequiredService<InMemoryBackgroundJobTransport>());
        services.AddSingleton<BackgroundJobTelemetry>();
        services.AddSingleton<BackgroundJobRunner>();
        var provider = services.BuildServiceProvider();

        try
        {
            BackgroundJobEnvelope envelope;
            Guid batchId;
            Guid expectedBedId;
            await using (var serviceScope = provider.CreateAsyncScope())
            {
                var db = serviceScope.ServiceProvider.GetRequiredService<AppDbContext>();
                await db.Database.EnsureCreatedAsync();
                var manager = new ApplicationUser { Id = managerId, UserName = "dorm-job-admin", DisplayName = "宿管" };
                var college = new College { Code = "DJ", Name = "后台任务学院" };
                var major = new Major { Code = "DJM", Name = "后台任务专业", CollegeId = college.Id, DegreeType = "工学" };
                var classRoom = new AdministrativeClass { Code = "DJ2026", Name = "后台任务班", MajorId = major.Id, Grade = 2026 };
                var student = new Student { StudentNumber = "DJ2026001", Name = "待分配学生", Gender = Gender.Male,
                    AdministrativeClassId = classRoom.Id, EnrollmentYear = 2026, EnrollmentDate = new DateOnly(2026, 9, 1) };
                var building = new DormitoryBuilding { Code = "DJ", Name = "任务宿舍", FloorCount = 6, GenderPolicy = DormitoryGenderPolicy.Male };
                var room = new DormitoryRoom { DormitoryBuildingId = building.Id, RoomNumber = "101", Floor = 1 };
                var bed = new DormitoryBed { DormitoryRoomId = room.Id, BedNumber = "1" };
                var batch = new DormitoryAllocationBatch
                {
                    Name = "自动分配测试", Mode = DormitoryAllocationMode.Automatic,
                    Status = DormitoryAllocationBatchStatus.Queued, RequestedCount = 1,
                    CreatedByUserId = manager.Id,
                    RequestPayload = JsonSerializer.Serialize(new DormitoryAllocationJobPayload([student.Id], []))
                };
                var outbox = BackgroundJobOutboxMessage.Create(BackgroundJobKind.DormitoryAutomaticAllocation, batch.Id);
                outbox.State = BackgroundJobOutboxState.Published;
                db.AddRange(manager, college);
                await db.SaveChangesAsync();
                db.AddRange(major, building);
                await db.SaveChangesAsync();
                db.AddRange(classRoom, room);
                await db.SaveChangesAsync();
                db.AddRange(student, bed, batch, outbox);
                await db.SaveChangesAsync();
                batchId = batch.Id;
                expectedBedId = bed.Id;
                envelope = new BackgroundJobEnvelope(outbox.Id, outbox.JobKind, outbox.JobId);
            }

            var outcome = await provider.GetRequiredService<BackgroundJobRunner>()
                .RunAsync(envelope, CancellationToken.None);

            Assert.Equal(BackgroundJobRunOutcome.Completed, outcome.Outcome);
            await using var assertScope = provider.CreateAsyncScope();
            var assertDb = assertScope.ServiceProvider.GetRequiredService<AppDbContext>();
            var persistedBatch = await assertDb.DormitoryAllocationBatches.SingleAsync(x => x.Id == batchId);
            Assert.Equal(DormitoryAllocationBatchStatus.PreviewReady, persistedBatch.Status);
            Assert.Contains(expectedBedId.ToString(), persistedBatch.ResultPayload);
            Assert.Equal(BackgroundJobOutboxState.Completed,
                (await assertDb.BackgroundJobOutboxMessages.SingleAsync()).State);
        }
        finally
        {
            await provider.DisposeAsync();
            File.Delete(databasePath);
        }
    }

    [Fact]
    public async Task Runner_processes_dormitory_hygiene_calculation_job()
    {
        var databasePath = Path.Combine(Path.GetTempPath(), $"jiaowu-dorm-hygiene-job-{Guid.NewGuid():N}.sqlite");
        var managerId = Guid.NewGuid();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddDbContext<AppDbContext>(options => options.UseSqlite($"Data Source={databasePath};Pooling=False"));
        services.AddScoped<DormitoryHygieneCalculationProcessor>();
        services.AddSingleton<ICurrentUserDataScope>(new FixedScope(managerId));
        services.AddSingleton(new BackgroundJobOptions());
        services.AddSingleton<InMemoryBackgroundJobTransport>();
        services.AddSingleton<IBackgroundJobTransport>(provider => provider.GetRequiredService<InMemoryBackgroundJobTransport>());
        services.AddSingleton<BackgroundJobTelemetry>();
        services.AddSingleton<BackgroundJobRunner>();
        var provider = services.BuildServiceProvider();

        try
        {
            BackgroundJobEnvelope envelope;
            Guid calculationId;
            await using (var serviceScope = provider.CreateAsyncScope())
            {
                var db = serviceScope.ServiceProvider.GetRequiredService<AppDbContext>();
                await db.Database.EnsureCreatedAsync();
                var manager = new ApplicationUser { Id = managerId, UserName = "hygiene-job-admin", DisplayName = "宿管" };
                var term = new AcademicTerm
                {
                    Code = "HYGIENE", Name = "卫生汇总测试学期", AcademicYear = "2026-2027",
                    Season = TermSeason.Autumn, StartDate = new DateOnly(2026, 9, 1), EndDate = new DateOnly(2027, 1, 15)
                };
                var college = new College { Code = "HJ", Name = "汇总任务学院" };
                var major = new Major { Code = "HJM", Name = "汇总任务专业", CollegeId = college.Id, DegreeType = "工学" };
                var classRoom = new AdministrativeClass { Code = "HJ2026", Name = "汇总任务班", MajorId = major.Id, Grade = 2026 };
                var student = new Student { StudentNumber = "HJ2026001", Name = "汇总学生", AdministrativeClassId = classRoom.Id,
                    EnrollmentYear = 2026, EnrollmentDate = new DateOnly(2026, 9, 1) };
                var building = new DormitoryBuilding { Code = "HJ", Name = "汇总宿舍", FloorCount = 6 };
                var room = new DormitoryRoom { DormitoryBuildingId = building.Id, RoomNumber = "101", Floor = 1 };
                var bed = new DormitoryBed { DormitoryRoomId = room.Id, BedNumber = "1" };
                var batch = new DormitoryHygieneBatch
                {
                    Name = "汇总检查", InspectionDate = new DateOnly(2026, 10, 1), Status = DormitoryHygieneBatchStatus.Published
                };
                var calculation = new DormitoryHygieneCalculation
                {
                    AcademicTermId = term.Id, CreatedByUserId = manager.Id, SelectedBatchCount = 1
                };
                var outbox = BackgroundJobOutboxMessage.Create(BackgroundJobKind.DormitoryHygieneCalculation, calculation.Id);
                outbox.State = BackgroundJobOutboxState.Published;
                db.AddRange(manager, term, college);
                await db.SaveChangesAsync();
                db.AddRange(major, building);
                await db.SaveChangesAsync();
                db.AddRange(classRoom, room);
                await db.SaveChangesAsync();
                db.AddRange(student, bed, batch, calculation);
                await db.SaveChangesAsync();
                db.AddRange(
                    new DormitoryOccupancy { StudentId = student.Id, DormitoryBedId = bed.Id, CheckInDate = new DateOnly(2026, 9, 1) },
                    new DormitoryHygieneScore { DormitoryHygieneBatchId = batch.Id, DormitoryRoomId = room.Id,
                        FloorScore = 18, BeddingScore = 18, BelongingsScore = 18, FacilitiesScore = 18,
                        SafetyScore = 18, TotalScore = 90, Grade = DormitoryHygieneGrade.Excellent },
                    new DormitoryHygieneCalculationBatch { DormitoryHygieneCalculationId = calculation.Id,
                        DormitoryHygieneBatchId = batch.Id },
                    outbox);
                await db.SaveChangesAsync();
                calculationId = calculation.Id;
                envelope = new BackgroundJobEnvelope(outbox.Id, outbox.JobKind, outbox.JobId);
            }

            var outcome = await provider.GetRequiredService<BackgroundJobRunner>()
                .RunAsync(envelope, CancellationToken.None);

            Assert.Equal(BackgroundJobRunOutcome.Completed, outcome.Outcome);
            await using var assertScope = provider.CreateAsyncScope();
            var assertDb = assertScope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(DormitoryHygieneCalculationStatus.Succeeded,
                (await assertDb.DormitoryHygieneCalculations.SingleAsync(x => x.Id == calculationId)).Status);
            Assert.Equal(90m, (await assertDb.DormitoryHygieneStudentSummaries.SingleAsync()).AverageScore);
            Assert.Equal(BackgroundJobOutboxState.Completed,
                (await assertDb.BackgroundJobOutboxMessages.SingleAsync()).State);
        }
        finally
        {
            await provider.DisposeAsync();
            File.Delete(databasePath);
        }
    }

    private sealed class FixedScope(Guid userId) : ICurrentUserDataScope
    {
        public CurrentUserScope Current { get; } = new(userId, "宿管", null, DataScope.All,
            new HashSet<string>([SystemRoles.DormitoryAdmin]));
    }
}
