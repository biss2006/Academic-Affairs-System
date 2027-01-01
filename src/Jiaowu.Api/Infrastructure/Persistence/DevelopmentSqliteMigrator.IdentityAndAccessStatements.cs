using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private static readonly string[] UserNavigationPreferencesStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "UserNavigationPreferences" (
            "UserId" TEXT NOT NULL CONSTRAINT "PK_UserNavigationPreferences" PRIMARY KEY,
            "SchemaVersion" INTEGER NOT NULL,
            "ConfigurationJson" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_UserNavigationPreferences_AspNetUsers_UserId"
                FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
        );
        """
    ];

    private static readonly string[] RefreshSessionsStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "RefreshSessions" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_RefreshSessions" PRIMARY KEY,
            "UserId" TEXT NOT NULL,
            "TokenHash" TEXT NOT NULL,
            "ClientType" TEXT NOT NULL,
            "SecurityStamp" TEXT NOT NULL,
            "ExpiresAt" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "LastRefreshedAt" TEXT NOT NULL,
            "RevokedAt" TEXT NULL,
            "ReplacedBySessionId" TEXT NULL,
            CONSTRAINT "FK_RefreshSessions_AspNetUsers_UserId"
                FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE CASCADE
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_RefreshSessions_TokenHash"
            ON "RefreshSessions" ("TokenHash");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_RefreshSessions_UserId_ExpiresAt"
            ON "RefreshSessions" ("UserId", "ExpiresAt");
        """
    ];

    private static readonly string[] StudentPersonalProfileStatements =
    [
        """ALTER TABLE "Students" ADD COLUMN "Biography" TEXT NULL;""",
        """ALTER TABLE "Students" ADD COLUMN "CurrentAddress" TEXT NULL;""",
        """ALTER TABLE "Students" ADD COLUMN "EmergencyContactName" TEXT NULL;""",
        """ALTER TABLE "Students" ADD COLUMN "EmergencyContactPhone" TEXT NULL;""",
        """ALTER TABLE "Students" ADD COLUMN "EmergencyContactRelationship" TEXT NULL;""",
        """ALTER TABLE "Students" ADD COLUMN "EnglishName" TEXT NULL;""",
        """ALTER TABLE "Students" ADD COLUMN "Ethnicity" TEXT NULL;""",
        """ALTER TABLE "Students" ADD COLUMN "HouseholdAddress" TEXT NULL;""",
        """ALTER TABLE "Students" ADD COLUMN "IdCardNumber" TEXT NULL;""",
        """ALTER TABLE "Students" ADD COLUMN "Nationality" TEXT NULL;""",
        """ALTER TABLE "Students" ADD COLUMN "NativePlace" TEXT NULL;""",
        """ALTER TABLE "Students" ADD COLUMN "PoliticalStatus" TEXT NULL;""",
        """ALTER TABLE "Students" ADD COLUMN "PostalCode" TEXT NULL;""",
        """ALTER TABLE "Students" ADD COLUMN "Qq" TEXT NULL;""",
        """ALTER TABLE "Students" ADD COLUMN "SpecialNeeds" TEXT NULL;""",
        """ALTER TABLE "Students" ADD COLUMN "SpecialTags" TEXT NULL;""",
        """ALTER TABLE "Students" ADD COLUMN "WeChat" TEXT NULL;"""
    ];

    private static readonly string[] PasskeyCeremonyStatesStatements =
    [
        """
        CREATE TABLE "PasskeyCeremonyStates" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_PasskeyCeremonyStates" PRIMARY KEY,
            "TokenHash" TEXT NOT NULL,
            "PayloadJson" TEXT NOT NULL,
            "ExpiresAt" TEXT NOT NULL,
            "ConsumedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL
        );
        """,
        """CREATE UNIQUE INDEX "IX_PasskeyCeremonyStates_TokenHash" ON "PasskeyCeremonyStates" ("TokenHash");""",
        """CREATE INDEX "IX_PasskeyCeremonyStates_ExpiresAt" ON "PasskeyCeremonyStates" ("ExpiresAt");"""
    ];
}
