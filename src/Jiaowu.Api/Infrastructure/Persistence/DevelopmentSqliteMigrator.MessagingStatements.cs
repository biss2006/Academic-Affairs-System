using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private static readonly string[] UnifiedMessageCenterStatements =
    [
        """
        CREATE TABLE "MessageDispatches" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_MessageDispatches" PRIMARY KEY,
            "SenderUserId" TEXT NOT NULL,
            "SenderName" TEXT NOT NULL,
            "Title" TEXT NOT NULL,
            "Content" TEXT NOT NULL,
            "Category" INTEGER NOT NULL,
            "AudienceType" INTEGER NOT NULL,
            "AudienceId" TEXT NULL,
            "AudienceName" TEXT NOT NULL,
            "RecipientCount" INTEGER NOT NULL,
            "LinkUrl" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL
        );
        """,
        """CREATE INDEX "IX_MessageDispatches_SenderUserId_CreatedAt" ON "MessageDispatches" ("SenderUserId", "CreatedAt");""",
        """ALTER TABLE "Notifications" ADD COLUMN "Category" INTEGER NOT NULL DEFAULT 1;""",
        """ALTER TABLE "Notifications" ADD COLUMN "MessageDispatchId" TEXT NULL REFERENCES "MessageDispatches" ("Id") ON DELETE CASCADE;""",
        """CREATE INDEX "IX_Notifications_MessageDispatchId" ON "Notifications" ("MessageDispatchId");""",
        """CREATE INDEX "IX_Notifications_UserId_Category_CreatedAt" ON "Notifications" ("UserId", "Category", "CreatedAt");"""
    ];

    private static readonly string[] NotificationInboxIndexesStatements =
    [
        """DROP INDEX IF EXISTS "IX_Notifications_UserId_IsRead";""",
        """DROP INDEX IF EXISTS "IX_Notifications_UserId_Category_CreatedAt";""",
        """CREATE INDEX IF NOT EXISTS "IX_Notifications_UserId_CreatedAt_Id" ON "Notifications" ("UserId", "CreatedAt", "Id");""",
        """CREATE INDEX IF NOT EXISTS "IX_Notifications_UserId_IsRead_CreatedAt_Id" ON "Notifications" ("UserId", "IsRead", "CreatedAt", "Id");""",
        """CREATE INDEX IF NOT EXISTS "IX_Notifications_UserId_Category_CreatedAt_Id" ON "Notifications" ("UserId", "Category", "CreatedAt", "Id");"""
    ];

    private static readonly string[] MultiChannelNotificationStatements =
    [
        """
        CREATE TABLE "NotificationPreferences" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_NotificationPreferences" PRIMARY KEY,
            "UserId" TEXT NOT NULL,
            "EmailEnabled" INTEGER NOT NULL,
            "WebPushEnabled" INTEGER NOT NULL,
            "QuietHoursEnabled" INTEGER NOT NULL,
            "QuietStartMinute" INTEGER NOT NULL,
            "QuietEndMinute" INTEGER NOT NULL,
            "TimeZoneId" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_NotificationPreferences_AspNetUsers_UserId" FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
        );
        """,
        """CREATE UNIQUE INDEX "IX_NotificationPreferences_UserId" ON "NotificationPreferences" ("UserId");""",
        """
        CREATE TABLE "WebPushSubscriptions" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_WebPushSubscriptions" PRIMARY KEY,
            "UserId" TEXT NOT NULL,
            "Endpoint" TEXT NOT NULL,
            "EndpointHash" TEXT NOT NULL,
            "P256dh" TEXT NOT NULL,
            "Auth" TEXT NOT NULL,
            "UserAgent" TEXT NULL,
            "ExpiresAt" TEXT NULL,
            "LastSeenAt" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_WebPushSubscriptions_AspNetUsers_UserId" FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
        );
        """,
        """CREATE UNIQUE INDEX "IX_WebPushSubscriptions_EndpointHash" ON "WebPushSubscriptions" ("EndpointHash");""",
        """CREATE INDEX "IX_WebPushSubscriptions_UserId_LastSeenAt" ON "WebPushSubscriptions" ("UserId", "LastSeenAt");""",
        """
        CREATE TABLE "NotificationDeliveries" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_NotificationDeliveries" PRIMARY KEY,
            "NotificationId" TEXT NOT NULL,
            "UserId" TEXT NOT NULL,
            "Channel" INTEGER NOT NULL,
            "WebPushSubscriptionId" TEXT NULL,
            "TargetKey" TEXT NOT NULL,
            "State" INTEGER NOT NULL,
            "AttemptCount" INTEGER NOT NULL,
            "NextAttemptAt" TEXT NOT NULL,
            "LastAttemptAt" TEXT NULL,
            "DeliveredAt" TEXT NULL,
            "ProviderMessageId" TEXT NULL,
            "LastError" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_NotificationDeliveries_Notifications_NotificationId" FOREIGN KEY ("NotificationId") REFERENCES "Notifications" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_NotificationDeliveries_AspNetUsers_UserId" FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_NotificationDeliveries_WebPushSubscriptions_WebPushSubscriptionId" FOREIGN KEY ("WebPushSubscriptionId") REFERENCES "WebPushSubscriptions" ("Id") ON DELETE SET NULL
        );
        """,
        """CREATE UNIQUE INDEX "IX_NotificationDeliveries_NotificationId_Channel_TargetKey" ON "NotificationDeliveries" ("NotificationId", "Channel", "TargetKey");""",
        """CREATE INDEX "IX_NotificationDeliveries_State_NextAttemptAt" ON "NotificationDeliveries" ("State", "NextAttemptAt");""",
        """CREATE INDEX "IX_NotificationDeliveries_UserId_CreatedAt_Id" ON "NotificationDeliveries" ("UserId", "CreatedAt", "Id");""",
        """CREATE INDEX "IX_NotificationDeliveries_WebPushSubscriptionId" ON "NotificationDeliveries" ("WebPushSubscriptionId");"""
    ];
}
