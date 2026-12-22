using Jiaowu.Api.Infrastructure.Analytics;
using Jiaowu.Api.Infrastructure.Facilities;
using Jiaowu.Api.Infrastructure.Grades;
using Jiaowu.Api.Infrastructure.Notifications;
using Jiaowu.Api.Infrastructure.Operations;
using Jiaowu.Api.Infrastructure.Plugins;
using Jiaowu.Api.Infrastructure.Scheduling;

namespace Jiaowu.Api.Infrastructure.BackgroundJobs;

internal enum JobHostRole { Combined, Api, Worker }

internal static class BackgroundJobHost
{
    internal static JobHostRole ParseRole(BackgroundJobOptions options)
    {
        if (options.WorkerHealthPort is < 0 or > 65535)
            throw new InvalidOperationException("BackgroundJobs:WorkerHealthPort must be between 0 and 65535.");
        return options.Role.Trim().ToLowerInvariant() switch
        {
            "combined" => JobHostRole.Combined,
            "api" => JobHostRole.Api,
            "worker" => JobHostRole.Worker,
            _ => throw new InvalidOperationException("BackgroundJobs:Role must be Combined, Api or Worker.")
        };
    }

    internal static void AddJobHostedServices(this IServiceCollection services, JobHostRole role, bool rabbitMq)
    {
        if (role != JobHostRole.Worker)
            services.AddHostedService<PluginActivationReconciler>();
        if (role == JobHostRole.Api)
            return;

        services.AddHostedService<WarningCheckWorker>();
        services.AddHostedService<CourseGradeStatisticsRefreshWorker>();
        services.AddHostedService<GraduationRetakeGradeReminderWorker>();
        services.AddHostedService<Jiaowu.Api.Infrastructure.Assessments.ComprehensiveAssessmentLiveRefreshWorker>();
        services.AddHostedService<ClickHouseAnalyticsProjectionWorker>();
        services.AddHostedService<AuditLogRetentionWorker>();
        services.AddHostedService<ClassroomRepairNotificationWorker>();
        services.AddHostedService<NotificationDeliveryWorker>();
        if (rabbitMq)
            services.AddHostedService<RabbitMqBackgroundJobWorker>();
        else
            services.AddHostedService<InMemoryBackgroundJobWorker>();
        services.AddHostedService<BackgroundJobOutboxPublisher>();
        services.AddHostedService<PluginBackgroundTaskWorker>();
    }
}
