using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private static readonly string[] AttendanceStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "AttendanceSheets" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_AttendanceSheets" PRIMARY KEY,
            "TeachingTaskId" TEXT NOT NULL,
            "Name" TEXT NOT NULL,
            "AttendanceDate" TEXT NOT NULL,
            "Status" INTEGER NOT NULL,
            "Notes" TEXT NULL,
            "SubmittedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_AttendanceSheets_TeachingTasks_TeachingTaskId"
                FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_AttendanceSheets_TeachingTaskId_AttendanceDate"
            ON "AttendanceSheets" ("TeachingTaskId", "AttendanceDate");
        """,
        """
        CREATE TABLE IF NOT EXISTS "AttendanceRecords" (
            "AttendanceSheetId" TEXT NOT NULL,
            "StudentId" TEXT NOT NULL,
            "Status" INTEGER NOT NULL,
            "Notes" TEXT NULL,
            CONSTRAINT "PK_AttendanceRecords" PRIMARY KEY ("AttendanceSheetId", "StudentId"),
            CONSTRAINT "FK_AttendanceRecords_AttendanceSheets_AttendanceSheetId"
                FOREIGN KEY ("AttendanceSheetId") REFERENCES "AttendanceSheets" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_AttendanceRecords_Students_StudentId"
                FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_AttendanceRecords_AttendanceSheetId_StudentId"
            ON "AttendanceRecords" ("AttendanceSheetId", "StudentId");
        """
    ];

    private static readonly string[] CourseAdjustmentsStatements =
    [
        """
        CREATE TABLE "CourseAdjustments" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_CourseAdjustments" PRIMARY KEY,
            "TeachingTaskId" TEXT NOT NULL,
            "Type" INTEGER NOT NULL,
            "Status" INTEGER NOT NULL,
            "ApplicantUserId" TEXT NOT NULL,
            "SourceScheduleEntryId" TEXT NULL,
            "SourceWeek" INTEGER NULL,
            "SourceDate" TEXT NULL,
            "SourceStartPeriod" INTEGER NULL,
            "SourcePeriodCount" INTEGER NULL,
            "SourceClassroomId" TEXT NULL,
            "TargetDate" TEXT NULL,
            "DayOfWeek" INTEGER NULL,
            "StartPeriod" INTEGER NULL,
            "PeriodCount" INTEGER NULL,
            "ClassroomId" TEXT NULL,
            "SubstituteTeacherId" TEXT NULL,
            "CancelWeek" INTEGER NULL,
            "CancelDate" TEXT NULL,
            "Reason" TEXT NOT NULL,
            "ReviewComment" TEXT NULL,
            "SubmittedAt" TEXT NULL,
            "ReviewedAt" TEXT NULL,
            "ReviewedByUserId" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_CourseAdjustments_TeachingTasks"
                FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id")
                ON DELETE RESTRICT,
            CONSTRAINT "FK_CourseAdjustments_Classrooms"
                FOREIGN KEY ("ClassroomId") REFERENCES "Classrooms" ("Id")
                ON DELETE SET NULL,
            CONSTRAINT "FK_CourseAdjustments_Teachers"
                FOREIGN KEY ("SubstituteTeacherId") REFERENCES "Teachers" ("Id")
                ON DELETE SET NULL
        );
        """,
        """CREATE INDEX "IX_CourseAdjustments_TeachingTaskId_Status" ON "CourseAdjustments" ("TeachingTaskId", "Status");""",
        """CREATE INDEX "IX_CourseAdjustments_ApplicantUserId" ON "CourseAdjustments" ("ApplicantUserId");""",
        """CREATE INDEX "IX_CourseAdjustments_Status_CreatedAt" ON "CourseAdjustments" ("Status", "CreatedAt");""",
        """
        CREATE TABLE "Notifications" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_Notifications" PRIMARY KEY,
            "UserId" TEXT NOT NULL,
            "Title" TEXT NOT NULL,
            "Content" TEXT NOT NULL,
            "IsRead" INTEGER NOT NULL,
            "LinkUrl" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL
        );
        """,
        """CREATE INDEX "IX_Notifications_UserId_IsRead" ON "Notifications" ("UserId", "IsRead");""",
        """CREATE INDEX "IX_Notifications_CreatedAt" ON "Notifications" ("CreatedAt");"""
    ];

    private static readonly string[] CourseAdjustmentOccurrencesStatements =
    [
        """ALTER TABLE "CourseAdjustments" ADD "SourceScheduleEntryId" TEXT NULL;""",
        """ALTER TABLE "CourseAdjustments" ADD "SourceWeek" INTEGER NULL;""",
        """ALTER TABLE "CourseAdjustments" ADD "SourceDate" TEXT NULL;""",
        """ALTER TABLE "CourseAdjustments" ADD "SourceStartPeriod" INTEGER NULL;""",
        """ALTER TABLE "CourseAdjustments" ADD "SourcePeriodCount" INTEGER NULL;""",
        """ALTER TABLE "CourseAdjustments" ADD "SourceClassroomId" TEXT NULL;""",
        """CREATE INDEX "IX_CourseAdjustments_SourceScheduleEntryId_SourceWeek" ON "CourseAdjustments" ("SourceScheduleEntryId", "SourceWeek");"""
    ];

    private static readonly string[] AttendanceAppealStatements =
    [
        """ALTER TABLE "AttendanceRecords" ADD COLUMN "AppealStatus" INTEGER NOT NULL DEFAULT 0;""",
        """ALTER TABLE "AttendanceRecords" ADD COLUMN "AppealReason" TEXT NULL;""",
        """ALTER TABLE "AttendanceRecords" ADD COLUMN "AppealSubmittedAt" TEXT NULL;""",
        """ALTER TABLE "AttendanceRecords" ADD COLUMN "AppealReviewComment" TEXT NULL;""",
        """ALTER TABLE "AttendanceRecords" ADD COLUMN "AppealReviewedAt" TEXT NULL;""",
        """CREATE INDEX IF NOT EXISTS "IX_AttendanceRecords_AppealStatus" ON "AttendanceRecords" ("AppealStatus");"""
    ];

    private static readonly string[] AttendanceCheckInStatements =
    [
        """ALTER TABLE "AttendanceSheets" ADD COLUMN "CheckInMethod" INTEGER NOT NULL DEFAULT 1;""",
        """ALTER TABLE "AttendanceSheets" ADD COLUMN "CheckInToken" TEXT NULL;""",
        """ALTER TABLE "AttendanceSheets" ADD COLUMN "CheckInStartsAt" TEXT NULL;""",
        """ALTER TABLE "AttendanceSheets" ADD COLUMN "CheckInEndsAt" TEXT NULL;""",
        """ALTER TABLE "AttendanceSheets" ADD COLUMN "TargetLatitude" TEXT NULL;""",
        """ALTER TABLE "AttendanceSheets" ADD COLUMN "TargetLongitude" TEXT NULL;""",
        """ALTER TABLE "AttendanceSheets" ADD COLUMN "LocationRadiusMeters" INTEGER NULL;""",
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_AttendanceSheets_CheckInToken" ON "AttendanceSheets" ("CheckInToken");""",
        """ALTER TABLE "AttendanceRecords" ADD COLUMN "CheckInAt" TEXT NULL;""",
        """ALTER TABLE "AttendanceRecords" ADD COLUMN "CheckedInMethod" INTEGER NULL;""",
        """ALTER TABLE "AttendanceRecords" ADD COLUMN "CheckInLatitude" TEXT NULL;""",
        """ALTER TABLE "AttendanceRecords" ADD COLUMN "CheckInLongitude" TEXT NULL;""",
        """ALTER TABLE "AttendanceRecords" ADD COLUMN "CheckInAccuracyMeters" REAL NULL;""",
        """ALTER TABLE "AttendanceRecords" ADD COLUMN "CheckInDistanceMeters" REAL NULL;"""
    ];

    private static readonly string[] AttendanceCheckInAuditStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "AttendanceCheckInAttempts" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_AttendanceCheckInAttempts" PRIMARY KEY,
            "AttendanceSheetId" TEXT NOT NULL,
            "StudentId" TEXT NOT NULL,
            "CheckInMethod" INTEGER NOT NULL,
            "IsSuccessful" INTEGER NOT NULL,
            "FailureCode" TEXT NULL,
            "DeviceIdentifierHash" TEXT NULL,
            "DevicePlatform" TEXT NULL,
            "IpAddress" TEXT NULL,
            "UserAgent" TEXT NULL,
            "RiskFlags" TEXT NULL,
            "Latitude" TEXT NULL,
            "Longitude" TEXT NULL,
            "AccuracyMeters" REAL NULL,
            "DistanceMeters" REAL NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_AttendanceCheckInAttempts_AttendanceSheets_AttendanceSheetId"
                FOREIGN KEY ("AttendanceSheetId") REFERENCES "AttendanceSheets" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_AttendanceCheckInAttempts_Students_StudentId"
                FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_AttendanceCheckInAttempts_AttendanceSheetId_StudentId_CreatedAt"
            ON "AttendanceCheckInAttempts" ("AttendanceSheetId", "StudentId", "CreatedAt");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_AttendanceCheckInAttempts_DeviceIdentifierHash_CreatedAt"
            ON "AttendanceCheckInAttempts" ("DeviceIdentifierHash", "CreatedAt");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_AttendanceCheckInAttempts_IpAddress_CreatedAt"
            ON "AttendanceCheckInAttempts" ("IpAddress", "CreatedAt");
        """
    ];
}
