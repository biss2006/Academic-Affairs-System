using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private static readonly string[] GradesStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "GradeSheets" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_GradeSheets" PRIMARY KEY,
            "TeachingTaskId" TEXT NOT NULL,
            "RegularWeight" TEXT NOT NULL,
            "FinalWeight" TEXT NOT NULL,
            "Status" INTEGER NOT NULL,
            "ReviewComment" TEXT NULL,
            "SubmittedAt" TEXT NULL,
            "ReviewedAt" TEXT NULL,
            "PublishedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_GradeSheets_TeachingTasks_TeachingTaskId"
                FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_GradeSheets_TeachingTaskId"
            ON "GradeSheets" ("TeachingTaskId");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_GradeSheets_Status"
            ON "GradeSheets" ("Status");
        """,
        """
        CREATE TABLE IF NOT EXISTS "GradeRecords" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_GradeRecords" PRIMARY KEY,
            "GradeSheetId" TEXT NOT NULL,
            "StudentId" TEXT NOT NULL,
            "RegularScore" TEXT NULL,
            "FinalScore" TEXT NULL,
            "TotalScore" TEXT NULL,
            "GradePoint" TEXT NULL,
            "ExamStatus" INTEGER NOT NULL,
            "Notes" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_GradeRecords_GradeSheets_GradeSheetId"
                FOREIGN KEY ("GradeSheetId") REFERENCES "GradeSheets" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_GradeRecords_Students_StudentId"
                FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_GradeRecords_GradeSheetId_StudentId"
            ON "GradeRecords" ("GradeSheetId", "StudentId");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_GradeRecords_StudentId_TotalScore"
            ON "GradeRecords" ("StudentId", "TotalScore");
        """
    ];

    private static readonly string[] FlexibleGradesNewStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "GradeItems" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_GradeItems" PRIMARY KEY,
            "GradeSheetId" TEXT NOT NULL,
            "Name" TEXT NOT NULL,
            "Weight" TEXT NOT NULL,
            "SortOrder" INTEGER NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_GradeItems_GradeSheets_GradeSheetId"
                FOREIGN KEY ("GradeSheetId") REFERENCES "GradeSheets" ("Id") ON DELETE CASCADE
        );
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_GradeItems_GradeSheetId_SortOrder"
            ON "GradeItems" ("GradeSheetId", "SortOrder");
        """,
        """
        CREATE TABLE IF NOT EXISTS "GradeItemScores" (
            "GradeRecordId" TEXT NOT NULL,
            "GradeItemId" TEXT NOT NULL,
            "Score" TEXT NULL,
            CONSTRAINT "PK_GradeItemScores" PRIMARY KEY ("GradeRecordId", "GradeItemId"),
            CONSTRAINT "FK_GradeItemScores_GradeRecords_GradeRecordId"
                FOREIGN KEY ("GradeRecordId") REFERENCES "GradeRecords" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_GradeItemScores_GradeItems_GradeItemId"
                FOREIGN KEY ("GradeItemId") REFERENCES "GradeItems" ("Id") ON DELETE RESTRICT
        );
        """
    ];

    private static readonly string[] FlexibleGradesUpgradeStatements =
    [
        """
        CREATE TABLE "GradeSheets_v2" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_GradeSheets" PRIMARY KEY,
            "TeachingTaskId" TEXT NOT NULL,
            "RegularWeight" TEXT NOT NULL,
            "FinalWeight" TEXT NOT NULL,
            "Status" INTEGER NOT NULL,
            "ReviewComment" TEXT NULL,
            "SubmittedAt" TEXT NULL,
            "ReviewedAt" TEXT NULL,
            "PublishedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_GradeSheets_TeachingTasks_TeachingTaskId"
                FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        INSERT INTO "GradeSheets_v2" ("Id","TeachingTaskId","RegularWeight","FinalWeight",
            "Status","ReviewComment","SubmittedAt","ReviewedAt","PublishedAt","CreatedAt","UpdatedAt")
        SELECT "Id","TeachingTaskId","RegularWeight","FinalWeight",
            "Status","ReviewComment","SubmittedAt","ReviewedAt","PublishedAt","CreatedAt","UpdatedAt"
        FROM "GradeSheets";
        """,
        "DROP TABLE \"GradeSheets\";",
        "ALTER TABLE \"GradeSheets_v2\" RENAME TO \"GradeSheets\";",
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_GradeSheets_TeachingTaskId"
            ON "GradeSheets" ("TeachingTaskId");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_GradeSheets_Status"
            ON "GradeSheets" ("Status");
        """,
        """
        CREATE TABLE "GradeRecords_v2" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_GradeRecords" PRIMARY KEY,
            "GradeSheetId" TEXT NOT NULL,
            "StudentId" TEXT NOT NULL,
            "RegularScore" TEXT NULL,
            "FinalScore" TEXT NULL,
            "TotalScore" TEXT NULL,
            "GradePoint" TEXT NULL,
            "ExamStatus" INTEGER NOT NULL,
            "Notes" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_GradeRecords_GradeSheets_GradeSheetId"
                FOREIGN KEY ("GradeSheetId") REFERENCES "GradeSheets" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_GradeRecords_Students_StudentId"
                FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        INSERT INTO "GradeRecords_v2" ("Id","GradeSheetId","StudentId","RegularScore","FinalScore",
            "TotalScore","GradePoint","ExamStatus","Notes","CreatedAt","UpdatedAt")
        SELECT "Id","GradeSheetId","StudentId","RegularScore","FinalScore",
            "TotalScore","GradePoint","ExamStatus","Notes","CreatedAt","UpdatedAt"
        FROM "GradeRecords";
        """,
        "DROP TABLE \"GradeRecords\";",
        "ALTER TABLE \"GradeRecords_v2\" RENAME TO \"GradeRecords\";",
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_GradeRecords_GradeSheetId_StudentId"
            ON "GradeRecords" ("GradeSheetId", "StudentId");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_GradeRecords_StudentId_TotalScore"
            ON "GradeRecords" ("StudentId", "TotalScore");
        """,
        """
        CREATE TABLE IF NOT EXISTS "GradeItems" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_GradeItems" PRIMARY KEY,
            "GradeSheetId" TEXT NOT NULL,
            "Name" TEXT NOT NULL,
            "Weight" TEXT NOT NULL,
            "SortOrder" INTEGER NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_GradeItems_GradeSheets_GradeSheetId"
                FOREIGN KEY ("GradeSheetId") REFERENCES "GradeSheets" ("Id") ON DELETE CASCADE
        );
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_GradeItems_GradeSheetId_SortOrder"
            ON "GradeItems" ("GradeSheetId", "SortOrder");
        """,
        """
        CREATE TABLE IF NOT EXISTS "GradeItemScores" (
            "GradeRecordId" TEXT NOT NULL,
            "GradeItemId" TEXT NOT NULL,
            "Score" TEXT NULL,
            CONSTRAINT "PK_GradeItemScores" PRIMARY KEY ("GradeRecordId", "GradeItemId"),
            CONSTRAINT "FK_GradeItemScores_GradeRecords_GradeRecordId"
                FOREIGN KEY ("GradeRecordId") REFERENCES "GradeRecords" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_GradeItemScores_GradeItems_GradeItemId"
                FOREIGN KEY ("GradeItemId") REFERENCES "GradeItems" ("Id") ON DELETE RESTRICT
        );
        """
    ];

    private static readonly string[] CourseGradeStatisticsStatements =
    [
        """CREATE TABLE IF NOT EXISTS "CourseGradeStatistics" ("Id" TEXT NOT NULL CONSTRAINT "PK_CourseGradeStatistics" PRIMARY KEY, "CourseId" TEXT NOT NULL, "AcademicTermId" TEXT NOT NULL, "Scope" INTEGER NOT NULL, "ScopeEntityId" TEXT NULL, "StudentCount" INTEGER NOT NULL, "PassedCount" INTEGER NOT NULL, "HighestScore" TEXT NOT NULL, "AverageScore" TEXT NOT NULL, "LowestScore" TEXT NOT NULL, "PassRate" TEXT NOT NULL, "CalculatedAt" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_CourseGradeStatistics_Courses_CourseId" FOREIGN KEY ("CourseId") REFERENCES "Courses" ("Id") ON DELETE RESTRICT, CONSTRAINT "FK_CourseGradeStatistics_AcademicTerms_AcademicTermId" FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id") ON DELETE RESTRICT);""",
        """CREATE UNIQUE INDEX IF NOT EXISTS "UX_CourseGradeStatistics_Scope" ON "CourseGradeStatistics" ("CourseId", "AcademicTermId", "Scope", "ScopeEntityId");""",
        """CREATE INDEX IF NOT EXISTS "IX_CourseGradeStatistics_AcademicTermId_Scope_ScopeEntityId" ON "CourseGradeStatistics" ("AcademicTermId", "Scope", "ScopeEntityId");""",
        """CREATE TABLE IF NOT EXISTS "CourseGradeStatisticsRefreshJobs" ("Id" TEXT NOT NULL CONSTRAINT "PK_CourseGradeStatisticsRefreshJobs" PRIMARY KEY, "GradeSheetId" TEXT NOT NULL, "Status" INTEGER NOT NULL, "StartedAt" TEXT NULL, "CompletedAt" TEXT NULL, "ErrorMessage" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_CourseGradeStatisticsRefreshJobs_GradeSheets_GradeSheetId" FOREIGN KEY ("GradeSheetId") REFERENCES "GradeSheets" ("Id") ON DELETE CASCADE);""",
        """CREATE INDEX IF NOT EXISTS "IX_CourseGradeStatisticsRefreshJobs_GradeSheetId" ON "CourseGradeStatisticsRefreshJobs" ("GradeSheetId");""",
        """CREATE INDEX IF NOT EXISTS "IX_CourseGradeStatisticsRefreshJobs_Status_CreatedAt" ON "CourseGradeStatisticsRefreshJobs" ("Status", "CreatedAt");"""
    ];

    private static readonly string[] CourseGradeDistributionStatements =
    [
        """ALTER TABLE "CourseGradeStatistics" ADD COLUMN "Below60Count" INTEGER NOT NULL DEFAULT 0;""",
        """ALTER TABLE "CourseGradeStatistics" ADD COLUMN "From60To69Count" INTEGER NOT NULL DEFAULT 0;""",
        """ALTER TABLE "CourseGradeStatistics" ADD COLUMN "From70To79Count" INTEGER NOT NULL DEFAULT 0;""",
        """ALTER TABLE "CourseGradeStatistics" ADD COLUMN "From80To89Count" INTEGER NOT NULL DEFAULT 0;""",
        """ALTER TABLE "CourseGradeStatistics" ADD COLUMN "From90To100Count" INTEGER NOT NULL DEFAULT 0;"""
    ];

    private static readonly string[] CourseGradeDistributionColumns =
    [
        "Below60Count",
        "From60To69Count",
        "From70To79Count",
        "From80To89Count",
        "From90To100Count"
    ];

    private static readonly string[] TeachingTaskGradeAnalyticsStatements =
    [
        """CREATE TABLE IF NOT EXISTS "TeachingTaskGradeStatistics" ("Id" TEXT NOT NULL CONSTRAINT "PK_TeachingTaskGradeStatistics" PRIMARY KEY, "GradeSheetId" TEXT NOT NULL, "TeachingTaskId" TEXT NOT NULL, "CourseId" TEXT NOT NULL, "AcademicTermId" TEXT NOT NULL, "StudentCount" INTEGER NOT NULL, "PassedCount" INTEGER NOT NULL, "ExcellentCount" INTEGER NOT NULL, "HighestScore" TEXT NOT NULL, "AverageScore" TEXT NOT NULL, "MedianScore" TEXT NOT NULL, "LowestScore" TEXT NOT NULL, "StandardDeviation" TEXT NOT NULL, "PassRate" TEXT NOT NULL, "ExcellentRate" TEXT NOT NULL, "CalculatedAt" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_TeachingTaskGradeStatistics_GradeSheets" FOREIGN KEY ("GradeSheetId") REFERENCES "GradeSheets" ("Id") ON DELETE CASCADE, CONSTRAINT "FK_TeachingTaskGradeStatistics_TeachingTasks" FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE CASCADE, CONSTRAINT "FK_TeachingTaskGradeStatistics_Courses" FOREIGN KEY ("CourseId") REFERENCES "Courses" ("Id") ON DELETE RESTRICT, CONSTRAINT "FK_TeachingTaskGradeStatistics_AcademicTerms" FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id") ON DELETE RESTRICT);""",
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_TeachingTaskGradeStatistics_GradeSheetId" ON "TeachingTaskGradeStatistics" ("GradeSheetId");""",
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_TeachingTaskGradeStatistics_TeachingTaskId" ON "TeachingTaskGradeStatistics" ("TeachingTaskId");""",
        """CREATE INDEX IF NOT EXISTS "IX_TeachingTaskGradeStatistics_CourseId_AcademicTermId" ON "TeachingTaskGradeStatistics" ("CourseId", "AcademicTermId");""",
        """CREATE INDEX IF NOT EXISTS "IX_TeachingTaskGradeStatistics_AcademicTermId" ON "TeachingTaskGradeStatistics" ("AcademicTermId");""",
        """CREATE TABLE IF NOT EXISTS "TeachingTaskGradeScoreBands" ("Id" TEXT NOT NULL CONSTRAINT "PK_TeachingTaskGradeScoreBands" PRIMARY KEY, "TeachingTaskGradeStatisticId" TEXT NOT NULL, "Label" TEXT NOT NULL, "LowerBound" TEXT NOT NULL, "UpperBound" TEXT NULL, "StudentCount" INTEGER NOT NULL, "SortOrder" INTEGER NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_TeachingTaskGradeScoreBands_Statistics" FOREIGN KEY ("TeachingTaskGradeStatisticId") REFERENCES "TeachingTaskGradeStatistics" ("Id") ON DELETE CASCADE);""",
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_TeachingTaskGradeScoreBands_StatisticId_SortOrder" ON "TeachingTaskGradeScoreBands" ("TeachingTaskGradeStatisticId", "SortOrder");"""
    ];

    private static readonly string[] CourseGradeStatisticsRefreshSettingsStatements =
    [
        """CREATE TABLE IF NOT EXISTS "CourseGradeStatisticsRefreshSettings" ("Id" TEXT NOT NULL CONSTRAINT "PK_CourseGradeStatisticsRefreshSettings" PRIMARY KEY, "Key" TEXT NOT NULL, "IsEnabled" INTEGER NOT NULL, "IntervalSeconds" INTEGER NOT NULL, "BatchSize" INTEGER NOT NULL, "LastRunAt" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL);""",
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_CourseGradeStatisticsRefreshSettings_Key" ON "CourseGradeStatisticsRefreshSettings" ("Key");"""
    ];

    private static readonly string[] GradeAnalyticsCommentStatements =
    [
        """
        CREATE TABLE "GradeAnalyticsComments" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_GradeAnalyticsComments" PRIMARY KEY,
            "CourseId" TEXT NOT NULL,
            "ParentCommentId" TEXT NULL,
            "AuthorUserId" TEXT NOT NULL,
            "IsAnonymous" INTEGER NOT NULL,
            "Content" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_GradeAnalyticsComments_Courses_CourseId"
                FOREIGN KEY ("CourseId") REFERENCES "Courses" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_GradeAnalyticsComments_AspNetUsers_AuthorUserId"
                FOREIGN KEY ("AuthorUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_GradeAnalyticsComments_ParentCommentId"
                FOREIGN KEY ("ParentCommentId") REFERENCES "GradeAnalyticsComments" ("Id") ON DELETE CASCADE
        );
        """,
        "CREATE INDEX \"IX_GradeAnalyticsComments_CourseId_CreatedAt_Id\" ON \"GradeAnalyticsComments\" (\"CourseId\", \"CreatedAt\", \"Id\");",
        "CREATE INDEX \"IX_GradeAnalyticsComments_ParentCommentId_CreatedAt_Id\" ON \"GradeAnalyticsComments\" (\"ParentCommentId\", \"CreatedAt\", \"Id\");",
        """CREATE TABLE "GradeAnalyticsCommentReactions" ("Id" TEXT NOT NULL CONSTRAINT "PK_GradeAnalyticsCommentReactions" PRIMARY KEY, "CommentId" TEXT NOT NULL, "UserId" TEXT NOT NULL, "Type" INTEGER NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_GradeAnalyticsCommentReactions_CommentId" FOREIGN KEY ("CommentId") REFERENCES "GradeAnalyticsComments" ("Id") ON DELETE CASCADE, CONSTRAINT "FK_GradeAnalyticsCommentReactions_UserId" FOREIGN KEY ("UserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT);""",
        "CREATE UNIQUE INDEX \"IX_GradeAnalyticsCommentReactions_CommentId_UserId_Type\" ON \"GradeAnalyticsCommentReactions\" (\"CommentId\", \"UserId\", \"Type\");",
        "CREATE INDEX \"IX_GradeAnalyticsComments_AuthorUserId\" ON \"GradeAnalyticsComments\" (\"AuthorUserId\");"
    ];

    private static readonly string[] GradeAppealStatements =
    [
        """ALTER TABLE "GradeModifications" ADD COLUMN "CurrentResult" INTEGER NULL;""",
        """ALTER TABLE "GradeModifications" ADD COLUMN "RequestedResult" INTEGER NULL;""",
        """
        CREATE TABLE "GradeAppeals" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_GradeAppeals" PRIMARY KEY,
            "GradeRecordId" TEXT NOT NULL,
            "StudentId" TEXT NOT NULL,
            "Reason" TEXT NOT NULL,
            "Status" INTEGER NOT NULL,
            "TeacherResponse" TEXT NULL,
            "ReviewedByUserId" TEXT NULL,
            "SubmittedAt" TEXT NOT NULL,
            "ReviewedAt" TEXT NULL,
            "WithdrawnAt" TEXT NULL,
            "GradeModificationId" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_GradeAppeals_GradeRecords_GradeRecordId" FOREIGN KEY ("GradeRecordId") REFERENCES "GradeRecords" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_GradeAppeals_Students_StudentId" FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_GradeAppeals_GradeModifications_GradeModificationId" FOREIGN KEY ("GradeModificationId") REFERENCES "GradeModifications" ("Id") ON DELETE SET NULL
        );
        """,
        """CREATE INDEX "IX_GradeAppeals_GradeRecordId_Status" ON "GradeAppeals" ("GradeRecordId", "Status");""",
        """CREATE INDEX "IX_GradeAppeals_StudentId_SubmittedAt" ON "GradeAppeals" ("StudentId", "SubmittedAt");""",
        """CREATE UNIQUE INDEX "IX_GradeAppeals_GradeModificationId" ON "GradeAppeals" ("GradeModificationId");"""
    ];
}
