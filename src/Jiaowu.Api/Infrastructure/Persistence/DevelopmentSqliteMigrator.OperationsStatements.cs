using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private static readonly string[] AppUpdateReleasesStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "AppUpdateReleases" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_AppUpdateReleases" PRIMARY KEY,
            "Platform" TEXT NOT NULL,
            "Channel" TEXT NOT NULL,
            "Version" TEXT NOT NULL,
            "NativeVersion" TEXT NOT NULL,
            "Status" TEXT NOT NULL,
            "ReleaseNotes" TEXT NULL,
            "FileName" TEXT NOT NULL,
            "FileSize" INTEGER NOT NULL,
            "Sha256" TEXT NOT NULL,
            "BundleContent" BLOB NOT NULL,
            "CreatedByUserName" TEXT NOT NULL,
            "PublishedByUserName" TEXT NULL,
            "PublishedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS
            "IX_AppUpdateReleases_Platform_Channel_NativeVersion_Version"
            ON "AppUpdateReleases"
                ("Platform", "Channel", "NativeVersion", "Version");
        """,
        """
        CREATE INDEX IF NOT EXISTS
            "IX_AppUpdateReleases_Platform_Channel_NativeVersion_Status"
            ON "AppUpdateReleases"
                ("Platform", "Channel", "NativeVersion", "Status");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_AppUpdateReleases_CreatedAt"
            ON "AppUpdateReleases" ("CreatedAt");
        """
    ];

    private static readonly string[] BackgroundJobOutboxStatements =
    [
        """
        CREATE TABLE "BackgroundJobOutboxMessages" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_BackgroundJobOutboxMessages" PRIMARY KEY,
            "JobKind" INTEGER NOT NULL,
            "JobId" TEXT NOT NULL,
            "State" INTEGER NOT NULL,
            "PublishAttempts" INTEGER NOT NULL,
            "ProcessingAttempts" INTEGER NOT NULL,
            "PublishedAt" TEXT NULL,
            "ProcessingToken" TEXT NULL,
            "LeaseExpiresAt" TEXT NULL,
            "CompletedAt" TEXT NULL,
            "LastError" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL
        );
        """,
        """
        CREATE UNIQUE INDEX "IX_BackgroundJobOutboxMessages_JobKind_JobId"
        ON "BackgroundJobOutboxMessages" ("JobKind", "JobId");
        """,
        """
        CREATE INDEX "IX_BackgroundJobOutboxMessages_LeaseExpiresAt"
        ON "BackgroundJobOutboxMessages" ("LeaseExpiresAt");
        """,
        """
        CREATE INDEX "IX_BackgroundJobOutboxMessages_State_CreatedAt"
        ON "BackgroundJobOutboxMessages" ("State", "CreatedAt");
        """,
        """
        CREATE INDEX "IX_BackgroundJobOutboxMessages_State_CompletedAt"
        ON "BackgroundJobOutboxMessages" ("State", "CompletedAt");
        """
    ];

    private static readonly string[] SwaggerDocumentationSettingStatements =
    [
        """
        CREATE TABLE "SystemFeatureSettings" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_SystemFeatureSettings" PRIMARY KEY,
            "Key" TEXT NOT NULL,
            "IsEnabled" INTEGER NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL
        );
        """,
        """
        CREATE UNIQUE INDEX "IX_SystemFeatureSettings_Key"
        ON "SystemFeatureSettings" ("Key");
        """
    ];

    private static readonly string[] UnifiedPluginPlatformStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "PluginInstallations" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_PluginInstallations" PRIMARY KEY,
            "PluginId" TEXT NOT NULL,
            "InstalledVersion" TEXT NOT NULL,
            "IsEnabled" INTEGER NOT NULL,
            "ChangedByUserId" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_PluginInstallations_PluginId"
        ON "PluginInstallations" ("PluginId");
        """
    ];

    private static readonly string[] PluginPackagesAndSdkStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "PluginPackageReleases" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_PluginPackageReleases" PRIMARY KEY,
            "PluginId" TEXT NOT NULL,
            "Name" TEXT NOT NULL,
            "Description" TEXT NOT NULL,
            "Category" TEXT NOT NULL,
            "Version" TEXT NOT NULL,
            "PublisherId" TEXT NOT NULL,
            "HostApiVersion" TEXT NOT NULL,
            "Sha256" TEXT NOT NULL,
            "ManifestJson" TEXT NOT NULL,
            "PackageContent" BLOB NOT NULL,
            "Signature" BLOB NOT NULL,
            "Status" INTEGER NOT NULL,
            "CreatedByUserId" TEXT NULL,
            "ActivationRequestedAt" TEXT NULL,
            "FailureMessage" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL
        );
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_PluginPackageReleases_PluginId_Version" ON "PluginPackageReleases" ("PluginId", "Version");""",
        """CREATE INDEX IF NOT EXISTS "IX_PluginPackageReleases_PluginId_Status" ON "PluginPackageReleases" ("PluginId", "Status");""",
        """
        CREATE TABLE IF NOT EXISTS "PluginMigrationHistory" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_PluginMigrationHistory" PRIMARY KEY,
            "PluginId" TEXT NOT NULL,
            "MigrationId" TEXT NOT NULL,
            "AppliedAt" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL
        );
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_PluginMigrationHistory_PluginId_MigrationId" ON "PluginMigrationHistory" ("PluginId", "MigrationId");"""
    ];

    private static readonly string[] ImportDataQualityCenterStatements =
    [
        """
        CREATE TABLE "DataImportBatches" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_DataImportBatches" PRIMARY KEY,
            "Module" TEXT NOT NULL,
            "Target" TEXT NOT NULL,
            "FileName" TEXT NOT NULL,
            "FileSize" INTEGER NOT NULL,
            "FileSha256" TEXT NOT NULL,
            "CreatedByUserId" TEXT NOT NULL,
            "CollegeId" TEXT NULL,
            "Status" INTEGER NOT NULL,
            "TotalRows" INTEGER NOT NULL,
            "CreatedCount" INTEGER NOT NULL,
            "UpdatedCount" INTEGER NOT NULL,
            "ErrorCount" INTEGER NOT NULL,
            "ErrorJson" TEXT NULL,
            "CompletedAt" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_DataImportBatches_AspNetUsers_CreatedByUserId" FOREIGN KEY ("CreatedByUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_DataImportBatches_Colleges_CollegeId" FOREIGN KEY ("CollegeId") REFERENCES "Colleges" ("Id") ON DELETE SET NULL
        );
        """,
        """CREATE INDEX "IX_DataImportBatches_CollegeId_CreatedAt" ON "DataImportBatches" ("CollegeId", "CreatedAt");""",
        """CREATE INDEX "IX_DataImportBatches_CreatedAt_Id" ON "DataImportBatches" ("CreatedAt", "Id");""",
        """CREATE INDEX "IX_DataImportBatches_CreatedByUserId_CreatedAt" ON "DataImportBatches" ("CreatedByUserId", "CreatedAt");""",
        """CREATE INDEX "IX_DataImportBatches_Status_CreatedAt" ON "DataImportBatches" ("Status", "CreatedAt");"""
    ];
}
