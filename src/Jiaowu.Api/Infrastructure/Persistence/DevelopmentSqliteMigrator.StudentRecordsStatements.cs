using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private static readonly string[] StudentStatusChangesStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "StudentStatusChanges" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_StudentStatusChanges" PRIMARY KEY,
            "StudentId" TEXT NOT NULL, "Type" INTEGER NOT NULL,
            "OriginalStatus" INTEGER NOT NULL, "TargetStatus" INTEGER NOT NULL,
            "Reason" TEXT NOT NULL, "State" INTEGER NOT NULL,
            "ReviewComment" TEXT NULL, "SubmittedAt" TEXT NOT NULL,
            "ReviewedAt" TEXT NULL, "ApprovedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_StudentStatusChanges_Students_StudentId"
              FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT
        );
        """,
        """CREATE INDEX IF NOT EXISTS "IX_StudentStatusChanges_StudentId_State" ON "StudentStatusChanges" ("StudentId", "State");"""
    ];

    private static readonly string[] StudentStatusChangeHistoryStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "StudentStatusChangeEvents" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_StudentStatusChangeEvents" PRIMARY KEY,
            "StudentStatusChangeId" TEXT NOT NULL, "FromState" INTEGER NOT NULL,
            "ToState" INTEGER NOT NULL, "ActorUserId" TEXT NOT NULL,
            "OccurredAt" TEXT NOT NULL, "Comment" TEXT NULL,
            "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_StudentStatusChangeEvents_StudentStatusChanges_StudentStatusChangeId"
              FOREIGN KEY ("StudentStatusChangeId") REFERENCES "StudentStatusChanges" ("Id") ON DELETE CASCADE
        );
        """,
        """CREATE INDEX IF NOT EXISTS "IX_StudentStatusChangeEvents_StudentStatusChangeId_OccurredAt" ON "StudentStatusChangeEvents" ("StudentStatusChangeId", "OccurredAt");"""
    ];

    private static readonly string[] StudentStatusCourseEffectsStatements =
    [
        """ALTER TABLE "StudentStatusChanges" ADD COLUMN "AffectedTermId" TEXT NULL REFERENCES "AcademicTerms" ("Id") ON DELETE RESTRICT;""",
        """CREATE INDEX IF NOT EXISTS "IX_StudentStatusChanges_AffectedTermId" ON "StudentStatusChanges" ("AffectedTermId");""",
        """
        CREATE TABLE IF NOT EXISTS "StudentStatusChangeCourseEffects" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_StudentStatusChangeCourseEffects" PRIMARY KEY,
            "StudentStatusChangeId" TEXT NOT NULL,
            "StudentId" TEXT NOT NULL,
            "TeachingTaskId" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            FOREIGN KEY ("StudentStatusChangeId") REFERENCES "StudentStatusChanges" ("Id") ON DELETE RESTRICT,
            FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT,
            FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE RESTRICT
        );
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_StudentStatusChangeCourseEffects_StudentId_TeachingTaskId" ON "StudentStatusChangeCourseEffects" ("StudentId", "TeachingTaskId");""",
        """CREATE INDEX IF NOT EXISTS "IX_StudentStatusChangeCourseEffects_StudentStatusChangeId" ON "StudentStatusChangeCourseEffects" ("StudentStatusChangeId");""",
        """CREATE INDEX IF NOT EXISTS "IX_StudentStatusChangeCourseEffects_TeachingTaskId" ON "StudentStatusChangeCourseEffects" ("TeachingTaskId");"""
    ];

    private static readonly string[] StudentStatusGradeArchiveStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "StudentStatusChangeGradeArchives" (
            "Id" TEXT NOT NULL PRIMARY KEY,
            "StudentStatusChangeId" TEXT NOT NULL,
            "StudentId" TEXT NOT NULL,
            "TeachingTaskId" TEXT NOT NULL,
            "GradeSheetId" TEXT NOT NULL,
            "OriginalGradeRecordId" TEXT NOT NULL,
            "ArchivedByUserId" TEXT NOT NULL,
            "ArchivedAt" TEXT NOT NULL,
            "SnapshotJson" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            FOREIGN KEY ("StudentStatusChangeId") REFERENCES "StudentStatusChanges" ("Id") ON DELETE RESTRICT,
            FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT,
            FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE RESTRICT,
            FOREIGN KEY ("GradeSheetId") REFERENCES "GradeSheets" ("Id") ON DELETE RESTRICT
        );
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_StudentStatusChangeGradeArchives_StudentStatusChangeId_OriginalGradeRecordId" ON "StudentStatusChangeGradeArchives" ("StudentStatusChangeId", "OriginalGradeRecordId");""",
        """CREATE INDEX IF NOT EXISTS "IX_StudentStatusChangeGradeArchives_StudentId_TeachingTaskId" ON "StudentStatusChangeGradeArchives" ("StudentId", "TeachingTaskId");""",
        """CREATE INDEX IF NOT EXISTS "IX_StudentStatusChangeGradeArchives_TeachingTaskId" ON "StudentStatusChangeGradeArchives" ("TeachingTaskId");""",
        """CREATE INDEX IF NOT EXISTS "IX_StudentStatusChangeGradeArchives_GradeSheetId" ON "StudentStatusChangeGradeArchives" ("GradeSheetId");"""
    ];

    private static readonly string[] StudentMilitaryDischargeStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "StudentMilitaryDischargeReports" (
            "Id" TEXT NOT NULL PRIMARY KEY,
            "StudentId" TEXT NOT NULL,
            "EnlistmentChangeId" TEXT NOT NULL,
            "DischargeDate" TEXT NOT NULL,
            "ReportedByUserId" TEXT NOT NULL,
            "ReportedAt" TEXT NOT NULL,
            "Notes" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT,
            FOREIGN KEY ("EnlistmentChangeId") REFERENCES "StudentStatusChanges" ("Id") ON DELETE RESTRICT
        );
        """,
        """CREATE INDEX IF NOT EXISTS "IX_StudentMilitaryDischargeReports_StudentId_ReportedAt" ON "StudentMilitaryDischargeReports" ("StudentId", "ReportedAt");""",
        """CREATE INDEX IF NOT EXISTS "IX_StudentMilitaryDischargeReports_EnlistmentChangeId" ON "StudentMilitaryDischargeReports" ("EnlistmentChangeId");"""
    ];

    private static readonly string[] StudentStatusExperimentEffectStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "StudentStatusChangeExperimentEffects" (
            "Id" TEXT NOT NULL PRIMARY KEY,
            "StudentStatusChangeId" TEXT NOT NULL,
            "ExperimentBookingId" TEXT NOT NULL,
            "ExperimentSessionId" TEXT NOT NULL,
            "StudentId" TEXT NOT NULL,
            "CancelledAt" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            FOREIGN KEY ("StudentStatusChangeId") REFERENCES "StudentStatusChanges" ("Id") ON DELETE RESTRICT,
            FOREIGN KEY ("ExperimentBookingId") REFERENCES "ExperimentBookings" ("Id") ON DELETE RESTRICT,
            FOREIGN KEY ("ExperimentSessionId") REFERENCES "ExperimentSessions" ("Id") ON DELETE RESTRICT,
            FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT
        );
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_StudentStatusChangeExperimentEffects_StudentStatusChangeId_ExperimentBookingId" ON "StudentStatusChangeExperimentEffects" ("StudentStatusChangeId", "ExperimentBookingId");""",
        """CREATE INDEX IF NOT EXISTS "IX_StudentStatusChangeExperimentEffects_ExperimentBookingId" ON "StudentStatusChangeExperimentEffects" ("ExperimentBookingId");""",
        """CREATE INDEX IF NOT EXISTS "IX_StudentStatusChangeExperimentEffects_ExperimentSessionId" ON "StudentStatusChangeExperimentEffects" ("ExperimentSessionId");""",
        """CREATE INDEX IF NOT EXISTS "IX_StudentStatusChangeExperimentEffects_StudentId" ON "StudentStatusChangeExperimentEffects" ("StudentId");"""
    ];

    private static readonly string[] GraduationAuditsStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "GraduationAuditBatches" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_GraduationAuditBatches" PRIMARY KEY,
            "Name" TEXT NOT NULL, "GraduationYear" INTEGER NOT NULL,
            "EnrollmentYear" INTEGER NOT NULL, "Status" INTEGER NOT NULL,
            "Notes" TEXT NULL, "CalculatedAt" TEXT NULL, "PublishedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL
        );
        """,
        """CREATE INDEX IF NOT EXISTS "IX_GraduationAuditBatches_GraduationYear_EnrollmentYear" ON "GraduationAuditBatches" ("GraduationYear", "EnrollmentYear");""",
        """CREATE INDEX IF NOT EXISTS "IX_GraduationAuditBatches_Status" ON "GraduationAuditBatches" ("Status");""",
        """
        CREATE TABLE IF NOT EXISTS "GraduationRetakeGradeReminders" (
            "GraduationAuditBatchId" TEXT NOT NULL PRIMARY KEY REFERENCES "GraduationAuditBatches" ("Id") ON DELETE CASCADE,
            "AcademicTermId" TEXT NOT NULL REFERENCES "AcademicTerms" ("Id") ON DELETE RESTRICT,
            "SendAt" TEXT NOT NULL,
            "ProcessedAt" TEXT NULL,
            "NotificationCount" INTEGER NOT NULL
        );
        """,
        """CREATE INDEX IF NOT EXISTS "IX_GraduationRetakeGradeReminders_AcademicTermId" ON "GraduationRetakeGradeReminders" ("AcademicTermId");""",
        """CREATE INDEX IF NOT EXISTS "IX_GraduationRetakeGradeReminders_ProcessedAt_SendAt" ON "GraduationRetakeGradeReminders" ("ProcessedAt", "SendAt");""",
        """
        CREATE TABLE IF NOT EXISTS "GraduationAuditResults" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_GraduationAuditResults" PRIMARY KEY,
            "GraduationAuditBatchId" TEXT NOT NULL, "StudentId" TEXT NOT NULL,
            "CurriculumPlanId" TEXT NULL, "StudentStatusSnapshot" INTEGER NOT NULL,
            "RequiredCredits" TEXT NOT NULL, "EarnedCredits" TEXT NOT NULL,
            "RequiredCourseCount" INTEGER NOT NULL,
            "PassedRequiredCourseCount" INTEGER NOT NULL,
            "FailedCourseCount" INTEGER NOT NULL,
            "MissingCourseNames" TEXT NOT NULL,
            "CalculatedConclusion" INTEGER NOT NULL, "Conclusion" INTEGER NOT NULL,
            "IsOverridden" INTEGER NOT NULL, "ReviewComment" TEXT NULL,
            "ReviewedAt" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_GraduationAuditResults_GraduationAuditBatches_GraduationAuditBatchId"
              FOREIGN KEY ("GraduationAuditBatchId") REFERENCES "GraduationAuditBatches" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_GraduationAuditResults_Students_StudentId"
              FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_GraduationAuditResults_CurriculumPlans_CurriculumPlanId"
              FOREIGN KEY ("CurriculumPlanId") REFERENCES "CurriculumPlans" ("Id") ON DELETE SET NULL
        );
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_GraduationAuditResults_GraduationAuditBatchId_StudentId" ON "GraduationAuditResults" ("GraduationAuditBatchId", "StudentId");""",
        """CREATE INDEX IF NOT EXISTS "IX_GraduationAuditResults_StudentId" ON "GraduationAuditResults" ("StudentId");""",
        """CREATE INDEX IF NOT EXISTS "IX_GraduationAuditResults_CurriculumPlanId" ON "GraduationAuditResults" ("CurriculumPlanId");""",
        """CREATE INDEX IF NOT EXISTS "IX_GraduationAuditResults_Conclusion_IsOverridden" ON "GraduationAuditResults" ("Conclusion", "IsOverridden");"""
    ];

    private static readonly string[] DegreeAwardsStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "DegreeAwardBatches" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_DegreeAwardBatches" PRIMARY KEY,
            "Name" TEXT NOT NULL, "GraduationYear" INTEGER NOT NULL,
            "DegreeName" TEXT NOT NULL, "MinimumGradePoint" TEXT NOT NULL,
            "Status" INTEGER NOT NULL, "Notes" TEXT NULL,
            "CalculatedAt" TEXT NULL, "PublishedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL
        );
        """,
        """CREATE INDEX IF NOT EXISTS "IX_DegreeAwardBatches_GraduationYear_Status" ON "DegreeAwardBatches" ("GraduationYear", "Status");""",
        """
        CREATE TABLE IF NOT EXISTS "DegreeAwardResults" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_DegreeAwardResults" PRIMARY KEY,
            "DegreeAwardBatchId" TEXT NOT NULL, "StudentId" TEXT NOT NULL,
            "GraduationAuditResultId" TEXT NULL, "AverageGradePoint" TEXT NOT NULL,
            "CalculatedConclusion" INTEGER NOT NULL, "Conclusion" INTEGER NOT NULL,
            "ExceptionReason" TEXT NOT NULL, "IsOverridden" INTEGER NOT NULL,
            "ReviewComment" TEXT NULL, "ReviewedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_DegreeAwardResults_DegreeAwardBatches_DegreeAwardBatchId"
              FOREIGN KEY ("DegreeAwardBatchId") REFERENCES "DegreeAwardBatches" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_DegreeAwardResults_Students_StudentId"
              FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_DegreeAwardResults_GraduationAuditResults_GraduationAuditResultId"
              FOREIGN KEY ("GraduationAuditResultId") REFERENCES "GraduationAuditResults" ("Id") ON DELETE RESTRICT
        );
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_DegreeAwardResults_DegreeAwardBatchId_StudentId" ON "DegreeAwardResults" ("DegreeAwardBatchId", "StudentId");""",
        """CREATE INDEX IF NOT EXISTS "IX_DegreeAwardResults_StudentId" ON "DegreeAwardResults" ("StudentId");""",
        """CREATE INDEX IF NOT EXISTS "IX_DegreeAwardResults_GraduationAuditResultId" ON "DegreeAwardResults" ("GraduationAuditResultId");""",
        """CREATE INDEX IF NOT EXISTS "IX_DegreeAwardResults_Conclusion_IsOverridden" ON "DegreeAwardResults" ("Conclusion", "IsOverridden");"""
    ];

    private static readonly string[] GraduationClearanceStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "GraduationClearanceBatches" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_GraduationClearanceBatches" PRIMARY KEY,
            "Name" TEXT NOT NULL, "GraduationYear" INTEGER NOT NULL,
            "Status" INTEGER NOT NULL, "Notes" TEXT NULL, "ClosedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL
        );
        """,
        """CREATE INDEX IF NOT EXISTS "IX_GraduationClearanceBatches_GraduationYear_Status" ON "GraduationClearanceBatches" ("GraduationYear", "Status");""",
        """
        CREATE TABLE IF NOT EXISTS "GraduationClearanceItems" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_GraduationClearanceItems" PRIMARY KEY,
            "GraduationClearanceBatchId" TEXT NOT NULL, "Code" TEXT NOT NULL,
            "Name" TEXT NOT NULL, "ResponsibleUnit" TEXT NOT NULL,
            "ResponsibleRole" TEXT NOT NULL, "IsRequired" INTEGER NOT NULL,
            "SortOrder" INTEGER NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_GraduationClearanceItems_GraduationClearanceBatches_GraduationClearanceBatchId"
              FOREIGN KEY ("GraduationClearanceBatchId") REFERENCES "GraduationClearanceBatches" ("Id") ON DELETE CASCADE
        );
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_GraduationClearanceItems_GraduationClearanceBatchId_Code" ON "GraduationClearanceItems" ("GraduationClearanceBatchId", "Code");""",
        """
        CREATE TABLE IF NOT EXISTS "GraduationClearanceRecords" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_GraduationClearanceRecords" PRIMARY KEY,
            "GraduationClearanceItemId" TEXT NOT NULL, "StudentId" TEXT NOT NULL,
            "Status" INTEGER NOT NULL, "Notes" TEXT NULL, "CompletedAt" TEXT NULL,
            "CompletedByUserId" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_GraduationClearanceRecords_GraduationClearanceItems_GraduationClearanceItemId"
              FOREIGN KEY ("GraduationClearanceItemId") REFERENCES "GraduationClearanceItems" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_GraduationClearanceRecords_Students_StudentId"
              FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT
        );
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_GraduationClearanceRecords_GraduationClearanceItemId_StudentId" ON "GraduationClearanceRecords" ("GraduationClearanceItemId", "StudentId");""",
        """CREATE INDEX IF NOT EXISTS "IX_GraduationClearanceRecords_StudentId_Status" ON "GraduationClearanceRecords" ("StudentId", "Status");"""
    ];

    private static readonly string[] StudentAcademicStatisticsStatements =
    [
        """
        CREATE TABLE "StudentAcademicStatistics" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_StudentAcademicStatistics" PRIMARY KEY,
            "StudentId" TEXT NOT NULL, "CourseCount" INTEGER NOT NULL,
            "Gpa" TEXT NULL, "WeightedAverageScore" TEXT NULL, "AverageScore" TEXT NULL,
            "CalculatedAt" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_StudentAcademicStatistics_Students_StudentId"
                FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE CASCADE
        );
        """,
        "CREATE UNIQUE INDEX \"IX_StudentAcademicStatistics_StudentId\" ON \"StudentAcademicStatistics\" (\"StudentId\");",
        "CREATE INDEX \"IX_StudentAcademicStatistics_CalculatedAt\" ON \"StudentAcademicStatistics\" (\"CalculatedAt\");",
        """
        CREATE TABLE "StudentAcademicTermStatistics" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_StudentAcademicTermStatistics" PRIMARY KEY,
            "StudentId" TEXT NOT NULL, "AcademicTermId" TEXT NOT NULL, "CourseCount" INTEGER NOT NULL,
            "Gpa" TEXT NULL, "WeightedAverageScore" TEXT NULL, "AverageScore" TEXT NULL,
            "CalculatedAt" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_StudentAcademicTermStatistics_Students_StudentId"
                FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_StudentAcademicTermStatistics_AcademicTerms_AcademicTermId"
                FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id") ON DELETE RESTRICT
        );
        """,
        "CREATE UNIQUE INDEX \"IX_StudentAcademicTermStatistics_StudentId_AcademicTermId\" ON \"StudentAcademicTermStatistics\" (\"StudentId\", \"AcademicTermId\");",
        "CREATE INDEX \"IX_StudentAcademicTermStatistics_AcademicTermId\" ON \"StudentAcademicTermStatistics\" (\"AcademicTermId\");"
    ];
}
