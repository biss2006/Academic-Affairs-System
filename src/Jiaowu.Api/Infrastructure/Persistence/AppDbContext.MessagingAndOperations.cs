using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Common;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class AppDbContext
{
    private static void ConfigureMessagingAndOperations(ModelBuilder builder)
    {
        builder.Entity<Notification>(entity =>
        {
            entity.Property(x => x.Title).HasMaxLength(200);
            entity.Property(x => x.Content).HasColumnType("longtext");
            entity.Property(x => x.LinkUrl).HasMaxLength(300);
            // Each inbox query starts with its recipient.  Keep the selected
            // sort fields in the index so large inboxes do not need a filesort.
            entity.HasIndex(x => new { x.UserId, x.CreatedAt, x.Id });
            entity.HasIndex(x => new { x.UserId, x.IsRead, x.CreatedAt, x.Id });
            entity.HasIndex(x => new { x.UserId, x.Category, x.CreatedAt, x.Id });
            entity.HasIndex(x => x.MessageDispatchId);
            entity.HasIndex(x => x.CreatedAt);
            entity.HasIndex(x => new { x.ExternalDeliveryPlannedAt, x.CreatedAt });
            entity.HasOne(x => x.MessageDispatch)
                .WithMany(x => x.Notifications)
                .HasForeignKey(x => x.MessageDispatchId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<NotificationTranslation>(entity =>
        {
            entity.ToTable("NotificationTranslations");
            entity.HasKey(x => new { x.NotificationId, x.Culture });
            entity.Property(x => x.Culture).HasMaxLength(20);
            entity.Property(x => x.Title).HasColumnType("text");
            entity.Property(x => x.Content).HasColumnType("longtext");
            entity.HasOne<Notification>().WithMany(x => x.Translations)
                .HasForeignKey(x => x.NotificationId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<NotificationPreference>(entity =>
        {
            entity.Property(x => x.TimeZoneId).HasMaxLength(100);
            entity.Property(x => x.DeliveryCulture).HasMaxLength(20);
            entity.HasIndex(x => x.UserId).IsUnique();
            entity.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<WebPushSubscription>(entity =>
        {
            entity.Property(x => x.Endpoint).HasColumnType("text");
            entity.Property(x => x.EndpointHash).HasMaxLength(64);
            entity.Property(x => x.P256dh).HasMaxLength(200);
            entity.Property(x => x.Auth).HasMaxLength(100);
            entity.Property(x => x.UserAgent).HasMaxLength(500);
            entity.HasIndex(x => x.EndpointHash).IsUnique();
            entity.HasIndex(x => new { x.UserId, x.LastSeenAt });
            entity.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<NotificationDelivery>(entity =>
        {
            entity.Property(x => x.TargetKey).HasMaxLength(64);
            entity.Property(x => x.ProviderMessageId).HasMaxLength(300);
            entity.Property(x => x.LastError).HasMaxLength(2000);
            entity.HasIndex(x => new { x.NotificationId, x.Channel, x.TargetKey })
                .IsUnique();
            entity.HasIndex(x => new { x.State, x.NextAttemptAt });
            entity.HasIndex(x => new { x.UserId, x.CreatedAt, x.Id });
            entity.HasOne(x => x.Notification).WithMany(x => x.Deliveries)
                .HasForeignKey(x => x.NotificationId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.WebPushSubscription).WithMany(x => x.Deliveries)
                .HasForeignKey(x => x.WebPushSubscriptionId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<DataImportBatch>(entity =>
        {
            entity.Property(x => x.Module).HasMaxLength(80);
            entity.Property(x => x.Target).HasMaxLength(120);
            entity.Property(x => x.FileName).HasMaxLength(255);
            entity.Property(x => x.FileSha256).HasMaxLength(64);
            entity.Property(x => x.ErrorJson).HasColumnType("longtext");
            entity.HasIndex(x => new { x.CreatedAt, x.Id });
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasIndex(x => new { x.CollegeId, x.CreatedAt });
            entity.HasIndex(x => new { x.CreatedByUserId, x.CreatedAt });
            entity.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<College>().WithMany()
                .HasForeignKey(x => x.CollegeId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<AcademicCalendarEvent>(entity =>
        {
            entity.Property(x => x.Title).HasMaxLength(120);
            entity.Property(x => x.Description).HasMaxLength(1000);
            entity.Property(x => x.AudienceRoles).HasMaxLength(300);
            entity.HasIndex(x => new { x.AcademicTermId, x.StartsOn });
            entity.HasIndex(x => new { x.AcademicTermId, x.Source, x.SourceYear, x.StartsOn });
            entity.HasIndex(x => new { x.IsEnabled, x.StartsOn });
            entity.HasOne(x => x.AcademicTerm).WithMany()
                .HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<MessageDispatch>(entity =>
        {
            entity.Property(x => x.SenderName).HasMaxLength(100);
            entity.Property(x => x.Title).HasMaxLength(200);
            entity.Property(x => x.Content).HasColumnType("longtext");
            entity.Property(x => x.AudienceName).HasMaxLength(200);
            entity.Property(x => x.LinkUrl).HasMaxLength(300);
            entity.HasIndex(x => new { x.SenderUserId, x.CreatedAt });
        });

        builder.Entity<AuditLog>(entity =>
        {
            entity.Property(x => x.Method).HasMaxLength(10);
            entity.Property(x => x.Path).HasMaxLength(300);
            entity.Property(x => x.UserName).HasMaxLength(100);
            entity.Property(x => x.IpAddress).HasMaxLength(64);
            entity.Property(x => x.RequestId).HasMaxLength(100);
            entity.Property(x => x.UserAgent).HasMaxLength(500);
            entity.Property(x => x.ErrorType).HasMaxLength(200);
            entity.HasIndex(x => new { x.CreatedAt, x.Id });
            entity.HasIndex(x => new { x.StatusCode, x.CreatedAt });
            entity.HasIndex(x => new { x.Method, x.CreatedAt });
            entity.HasIndex(x => new { x.UserId, x.CreatedAt });
        });

        builder.Entity<BackgroundJobOutboxMessage>(entity =>
        {
            entity.Property(x => x.LastError).HasMaxLength(2000);
            entity.HasIndex(x => new { x.JobKind, x.JobId }).IsUnique();
            entity.HasIndex(x => new { x.State, x.CreatedAt });
            entity.HasIndex(x => new { x.State, x.CompletedAt });
            entity.HasIndex(x => x.LeaseExpiresAt);
        });

        builder.Entity<AppUpdateRelease>(entity =>
        {
            entity.Property(x => x.Platform)
                .HasConversion<string>()
                .HasMaxLength(20);
            entity.Property(x => x.Channel)
                .HasConversion<string>()
                .HasMaxLength(20);
            entity.Property(x => x.Status)
                .HasConversion<string>()
                .HasMaxLength(20);
            entity.Property(x => x.Version).HasMaxLength(40);
            entity.Property(x => x.NativeVersion).HasMaxLength(40);
            entity.Property(x => x.ReleaseNotes).HasMaxLength(1000);
            entity.Property(x => x.FileName).HasMaxLength(180);
            entity.Property(x => x.Sha256).HasMaxLength(64);
            entity.Property(x => x.BundleContent).HasColumnType("longblob");
            entity.Property(x => x.CreatedByUserName).HasMaxLength(100);
            entity.Property(x => x.PublishedByUserName).HasMaxLength(100);
            entity.HasIndex(x => new
            {
                x.Platform,
                x.Channel,
                x.NativeVersion,
                x.Version
            }).IsUnique();
            entity.HasIndex(x => new
            {
                x.Platform,
                x.Channel,
                x.NativeVersion,
                x.Status
            });
            entity.HasIndex(x => x.CreatedAt);
        });

        builder.Entity<SystemFeatureSetting>(entity =>
        {
            entity.Property(x => x.Key).HasMaxLength(100);
            entity.HasIndex(x => x.Key).IsUnique();
        });

        builder.Entity<PluginInstallation>(entity =>
        {
            entity.Property(x => x.PluginId).HasMaxLength(100);
            entity.Property(x => x.InstalledVersion).HasMaxLength(32);
            entity.Property(x => x.ChangedByUserId).HasMaxLength(450);
            entity.HasIndex(x => x.PluginId).IsUnique();
        });

        builder.Entity<PluginPackageRelease>(entity =>
        {
            entity.Property(x => x.PluginId).HasMaxLength(100);
            entity.Property(x => x.Name).HasMaxLength(160);
            entity.Property(x => x.Description).HasMaxLength(1000);
            entity.Property(x => x.Category).HasMaxLength(80);
            entity.Property(x => x.Version).HasMaxLength(40);
            entity.Property(x => x.PublisherId).HasMaxLength(100);
            entity.Property(x => x.HostApiVersion).HasMaxLength(20);
            entity.Property(x => x.Sha256).HasMaxLength(64);
            entity.Property(x => x.ManifestJson).HasColumnType("longtext");
            entity.Property(x => x.PackageContent).HasColumnType("longblob");
            entity.Property(x => x.Signature).HasColumnType("longblob");
            entity.Property(x => x.CreatedByUserId).HasMaxLength(450);
            entity.Property(x => x.FailureMessage).HasMaxLength(1000);
            entity.HasIndex(x => new { x.PluginId, x.Version }).IsUnique();
            entity.HasIndex(x => new { x.PluginId, x.Status });
        });

        builder.Entity<PluginMigrationHistory>(entity =>
        {
            entity.Property(x => x.PluginId).HasMaxLength(100);
            entity.Property(x => x.MigrationId).HasMaxLength(120);
            entity.HasIndex(x => new { x.PluginId, x.MigrationId }).IsUnique();
        });

        builder.Entity<CourseGradeStatisticsRefreshSetting>(entity =>
        {
            entity.Property(x => x.Key).HasMaxLength(50);
            entity.HasIndex(x => x.Key).IsUnique();
        });

        builder.Entity<OfficialDocument>(entity =>
        {
            entity.Property(x => x.DocumentNumber).HasMaxLength(50);
            entity.Property(x => x.VerificationCodeHash).HasMaxLength(64);
            entity.Property(x => x.Purpose).HasMaxLength(200);
            entity.Property(x => x.SnapshotJson).HasColumnType("longtext");
            entity.Property(x => x.PdfContent).HasColumnType("longblob");
            entity.Property(x => x.PdfSha256).HasMaxLength(64);
            entity.Property(x => x.InvalidationReason).HasMaxLength(500);
            entity.HasIndex(x => x.DocumentNumber).IsUnique();
            entity.HasIndex(x => x.VerificationCodeHash).IsUnique();
            entity.HasIndex(x => new { x.StudentId, x.IssuedAt });
            entity.HasIndex(x => new { x.Status, x.IssuedAt });
            entity.HasOne(x => x.Student)
                .WithMany()
                .HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.IssuedByUser)
                .WithMany()
                .HasForeignKey(x => x.IssuedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.InvalidatedByUser)
                .WithMany()
                .HasForeignKey(x => x.InvalidatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => x.ReissuedFromDocumentId).IsUnique();
            entity.HasOne(x => x.ReissuedFromDocument)
                .WithMany()
                .HasForeignKey(x => x.ReissuedFromDocumentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<OfficialDocumentDownload>(entity =>
        {
            entity.Property(x => x.IpAddress).HasMaxLength(64);
            entity.Property(x => x.UserAgent).HasMaxLength(500);
            entity.HasIndex(x => new { x.OfficialDocumentId, x.CreatedAt });
            entity.HasIndex(x => new { x.DownloadedByUserId, x.CreatedAt });
            entity.HasOne(x => x.OfficialDocument)
                .WithMany(x => x.Downloads)
                .HasForeignKey(x => x.OfficialDocumentId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.DownloadedByUser)
                .WithMany()
                .HasForeignKey(x => x.DownloadedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
