using Jiaowu.Api.Modules.Examinations.Application.Commands;
using Jiaowu.Api.Modules.Examinations.Application.Queries;
using System.Net.Mail;
using Jiaowu.Api.Infrastructure.BackgroundJobs;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Modules.Graduation.Application.Commands;
using Jiaowu.Api.Infrastructure.Exams;
using Jiaowu.Api.Infrastructure.Facilities;
using Jiaowu.Api.Infrastructure.Observability;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.OfficialDocuments;
using Jiaowu.Api.Infrastructure.Operations;
using Jiaowu.Api.Infrastructure.Persistence;
using Jiaowu.Api.Infrastructure.Plugins;
using Jiaowu.Api.Infrastructure.Scheduling;
using Jiaowu.Api.Modules.Scheduling.Application.Commands;
using Jiaowu.Api.Infrastructure.Timetables;
using Jiaowu.Api.Controllers;
using Jiaowu.Plugin.Abstractions;

public partial class Program
{
    internal static void AddBusinessServices(
        WebApplicationBuilder builder,
        PluginPlatformOptions pluginOptions,
        BackgroundJobOptions backgroundJobOptions)
    {
        builder.Services.AddScoped<DatabaseInitializer>();
        builder.Services.AddScoped<DemoDataSeeder>();
        builder.Services.AddScoped<DevelopmentSqliteMigrator>();
        builder.Services.AddSingleton<BuiltInPluginCatalog>();
        builder.Services.AddSingleton(pluginOptions);
        builder.Services.AddScoped<PluginPackageValidator>();
        builder.Services.AddScoped<PluginPackageService>();
        builder.Services.AddScoped<PluginRuntimeService>();
        builder.Services.AddScoped<PluginMigrationRunner>();
        builder.Services.AddScoped<IPluginEventPublisher, PluginEventPublisher>();
        builder.Services.AddScoped<TimetableDataService>();
        builder.Services.AddScoped<PublishedTimetableProjectionService>();
        builder.Services.AddScoped<AutomaticScheduleGenerator>();
        builder.Services.AddScoped<PersonalCalendarService>();
        builder.Services.AddScoped<ClassroomReservationAvailabilityService>();
        builder.Services.AddScoped<ClassroomRepairNotificationService>();
        builder.Services.AddScoped<AutomaticScheduleJobProcessor>();
        builder.Services.AddScoped<SchedulePlanPublisher>();
        builder.Services.AddScoped<SchedulePublishJobProcessor>();
        builder.Services.AddScoped<ExamArrangementService>();
        builder.Services.AddScoped<MakeupExamEligibilityService>();
        builder.Services.AddScoped<MakeupExamArrangementService>();
        builder.Services.AddScoped<MakeupExamAutoJobProcessor>();
        builder.Services.AddScoped<ExamArrangementJobProcessor>();
        builder.Services.AddScoped<ExamSignInExportJobProcessor>();
        builder.Services.AddScoped<ExamPublishJobProcessor>();
        builder.Services.AddScoped<CourseGradeStatisticsRefreshJobProcessor>();
        builder.Services.AddScoped<Jiaowu.Api.Infrastructure.Dormitories.DormitoryHygieneCalculationProcessor>();
        builder.Services.AddScoped<Jiaowu.Api.Infrastructure.Assessments.ComprehensiveAssessmentCalculationProcessor>();
        builder.Services.AddScoped<StudentAcademicStatisticsService>();
        builder.Services.AddOptions<GradeAppealOptions>()
            .Bind(builder.Configuration.GetSection(GradeAppealOptions.SectionName))
            .Validate(x => x.WindowDays is >= 1 and <= 180,
                "GradeAppeals:WindowDays 必须在 1 到 180 天之间。")
            .ValidateOnStart();
        builder.Services.AddScoped<CourseGradeStatisticsRefreshScheduler>();
        builder.Services.AddScoped<Jiaowu.Api.Modules.Grades.Contracts.IGradeCorrectionPolicy,
            Jiaowu.Api.Modules.Grades.Application.GradeCorrectionPolicy>();
        builder.Services.AddScoped<GraduationRetakeGradeReminderService>();
        builder.Services.AddOptions<NotificationDeliveryOptions>()
            .Bind(builder.Configuration.GetSection(NotificationDeliveryOptions.SectionName))
            .Validate(x => x.PollSeconds is >= 1 and <= 300 &&
                           x.BatchSize is >= 1 and <= 1000 &&
                           x.MaxAttempts is >= 1 and <= 20,
                "NotificationDelivery 轮询、批量或重试参数超出允许范围。")
            .Validate(x => !x.Email.Enabled ||
                           (!string.IsNullOrWhiteSpace(x.Email.Host) &&
                            x.Email.Port is >= 1 and <= 65535 &&
                            MailAddress.TryCreate(x.Email.FromAddress, out _)),
                "启用邮件投递时必须配置有效的 SMTP 主机、端口和发件地址。")
            .Validate(x => !x.WebPush.Enabled ||
                           (!string.IsNullOrWhiteSpace(x.WebPush.Subject) &&
                            !string.IsNullOrWhiteSpace(x.WebPush.PublicKey) &&
                            !string.IsNullOrWhiteSpace(x.WebPush.PrivateKey) &&
                            x.WebPush.AllowedEndpointHostSuffixes.Length > 0),
                "启用 Web Push 时必须配置 VAPID Subject、公私钥和允许的端点域名。")
            .ValidateOnStart();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<BackgroundJobTelemetry>();
        builder.Services.AddScoped<BackgroundJobMonitoringService>();
        builder.Services.AddScoped<OperationalHealthService>();
        builder.Services.AddSingleton<DatabaseBackupService>();
        builder.Services.AddSingleton<BackgroundJobRunner>();
        if (backgroundJobOptions.UsesRabbitMq)
        {
            builder.Services.AddSingleton<
                IBackgroundJobTransport,
                RabbitMqBackgroundJobTransport>();
        }
        else
        {
            builder.Services.AddSingleton<InMemoryBackgroundJobTransport>();
            builder.Services.AddSingleton<IBackgroundJobTransport>(services =>
                services.GetRequiredService<InMemoryBackgroundJobTransport>());
        }
        builder.Services.AddScoped<IOfficialDocumentPdfGenerator, OfficialDocumentPdfGenerator>();
        builder.Services.AddScoped<OfficialDocumentService>();
    }
}
