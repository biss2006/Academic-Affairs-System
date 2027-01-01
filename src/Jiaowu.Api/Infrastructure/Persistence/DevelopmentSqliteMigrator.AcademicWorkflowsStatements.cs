using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private static readonly string[] ApprovalTableStatements =
    [
        """CREATE TABLE "CourseExemptions" ("Id" TEXT NOT NULL CONSTRAINT "PK_CourseExemptions" PRIMARY KEY, "StudentId" TEXT NOT NULL, "TeachingTaskId" TEXT NOT NULL, "Reason" TEXT NOT NULL, "Status" INTEGER NOT NULL, "ReviewComment" TEXT NULL, "SubmittedAt" TEXT NOT NULL, "ReviewedAt" TEXT NULL, "ReviewedByUserId" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_CourseExemptions_Students" FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT, CONSTRAINT "FK_CourseExemptions_TeachingTasks" FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE RESTRICT);""",
        """CREATE UNIQUE INDEX "IX_CourseExemptions_StudentId_TeachingTaskId" ON "CourseExemptions" ("StudentId", "TeachingTaskId");""",
        """CREATE INDEX "IX_CourseExemptions_Status_CreatedAt" ON "CourseExemptions" ("Status", "CreatedAt");""",

        """CREATE TABLE "DeferredExams" ("Id" TEXT NOT NULL CONSTRAINT "PK_DeferredExams" PRIMARY KEY, "StudentId" TEXT NOT NULL, "TeachingTaskId" TEXT NOT NULL, "Reason" TEXT NOT NULL, "Status" INTEGER NOT NULL, "ReviewComment" TEXT NULL, "SubmittedAt" TEXT NOT NULL, "ReviewedAt" TEXT NULL, "ReviewedByUserId" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_DeferredExams_Students" FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT, CONSTRAINT "FK_DeferredExams_TeachingTasks" FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE RESTRICT);""",
        """CREATE UNIQUE INDEX "IX_DeferredExams_StudentId_TeachingTaskId" ON "DeferredExams" ("StudentId", "TeachingTaskId");""",
        """CREATE INDEX "IX_DeferredExams_Status_CreatedAt" ON "DeferredExams" ("Status", "CreatedAt");""",

        """CREATE TABLE "GradeModifications" ("Id" TEXT NOT NULL CONSTRAINT "PK_GradeModifications" PRIMARY KEY, "GradeRecordId" TEXT NOT NULL, "CurrentScore" TEXT NOT NULL, "RequestedScore" TEXT NOT NULL, "Reason" TEXT NOT NULL, "Status" INTEGER NOT NULL, "ReviewComment" TEXT NULL, "ApplicantUserId" TEXT NOT NULL, "SubmittedAt" TEXT NOT NULL, "CollegeReviewedAt" TEXT NULL, "CollegeReviewedByUserId" TEXT NULL, "FinalReviewedAt" TEXT NULL, "FinalReviewedByUserId" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_GradeModifications_GradeRecords" FOREIGN KEY ("GradeRecordId") REFERENCES "GradeRecords" ("Id") ON DELETE RESTRICT);""",
        """CREATE INDEX "IX_GradeModifications_Status_CreatedAt" ON "GradeModifications" ("Status", "CreatedAt");""",

        """CREATE TABLE "CourseSubstitutions" ("Id" TEXT NOT NULL CONSTRAINT "PK_CourseSubstitutions" PRIMARY KEY, "StudentId" TEXT NOT NULL, "OriginalCourseId" TEXT NOT NULL, "SubstituteCourseId" TEXT NOT NULL, "Reason" TEXT NOT NULL, "Status" INTEGER NOT NULL, "ReviewComment" TEXT NULL, "SubmittedAt" TEXT NOT NULL, "ReviewedAt" TEXT NULL, "ReviewedByUserId" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_CourseSubstitutions_Students" FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT, CONSTRAINT "FK_CourseSubstitutions_OriginalCourse" FOREIGN KEY ("OriginalCourseId") REFERENCES "Courses" ("Id") ON DELETE RESTRICT, CONSTRAINT "FK_CourseSubstitutions_SubstituteCourse" FOREIGN KEY ("SubstituteCourseId") REFERENCES "Courses" ("Id") ON DELETE RESTRICT);""",
        """CREATE UNIQUE INDEX "IX_CourseSubstitutions_StudentId_OriginalCourseId" ON "CourseSubstitutions" ("StudentId", "OriginalCourseId");""",
        """CREATE INDEX "IX_CourseSubstitutions_Status_CreatedAt" ON "CourseSubstitutions" ("Status", "CreatedAt");"""
    ];

    private static readonly string[] AcademicWarningStatements =
    [
        """CREATE TABLE "WarningRules" ("Id" TEXT NOT NULL CONSTRAINT "PK_WarningRules" PRIMARY KEY, "Type" INTEGER NOT NULL, "Name" TEXT NOT NULL, "Threshold" TEXT NOT NULL, "IsEnabled" INTEGER NOT NULL, "NotifyStudent" INTEGER NOT NULL, "NotifyCounselor" INTEGER NOT NULL, "AcademicTermId" TEXT NOT NULL, "Description" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_WarningRules_AcademicTerms" FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id") ON DELETE CASCADE);""",
        """CREATE UNIQUE INDEX "IX_WarningRules_AcademicTermId_Type" ON "WarningRules" ("AcademicTermId", "Type");""",
        """CREATE TABLE "WarningRecords" ("Id" TEXT NOT NULL CONSTRAINT "PK_WarningRecords" PRIMARY KEY, "StudentId" TEXT NOT NULL, "Type" INTEGER NOT NULL, "Status" INTEGER NOT NULL, "TriggerValue" TEXT NOT NULL, "Detail" TEXT NOT NULL, "AcknowledgedAt" TEXT NULL, "AcknowledgeComment" TEXT NULL, "AcademicTermId" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_WarningRecords_Students" FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT);""",
        """CREATE UNIQUE INDEX "IX_WarningRecords_StudentId_AcademicTermId_Type" ON "WarningRecords" ("StudentId", "AcademicTermId", "Type");""",
        """CREATE INDEX "IX_WarningRecords_Status" ON "WarningRecords" ("Status");""",
        """ALTER TABLE "WarningRules" ADD COLUMN "AutoCheckEnabled" INTEGER NOT NULL DEFAULT 0;""",
        """ALTER TABLE "WarningRules" ADD COLUMN "CheckDayOfWeek" INTEGER NULL;""",
        """ALTER TABLE "WarningRules" ADD COLUMN "CheckHour" INTEGER NOT NULL DEFAULT 8;""",
        """ALTER TABLE "WarningRules" ADD COLUMN "CheckMinute" INTEGER NOT NULL DEFAULT 0;""",
        """ALTER TABLE "WarningRules" ADD COLUMN "LastCheckAt" TEXT NULL;"""
    ];

    private static readonly string[] AcademicTermArchivingStatements =
    [
        """ALTER TABLE "AcademicTerms" ADD COLUMN "IsArchived" INTEGER NOT NULL DEFAULT 0;""",
        """ALTER TABLE "AcademicTerms" ADD COLUMN "ArchivedAt" TEXT NULL;""",
        """CREATE INDEX IF NOT EXISTS "IX_AcademicTerms_IsArchived" ON "AcademicTerms" ("IsArchived");"""
    ];

    private const string TeachingEvaluationMigration = "TeachingEvaluation";

    private static readonly string[] TeachingEvaluationStatements =
    [
        """CREATE TABLE "EvaluationSetups" ("Id" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, "AcademicTermId" TEXT NOT NULL, "Name" TEXT NOT NULL, "Status" INTEGER NOT NULL, "StartsAt" TEXT NULL, "EndsAt" TEXT NULL, CONSTRAINT "PK_EvaluationSetups" PRIMARY KEY ("Id"), CONSTRAINT "FK_EvaluationSetups_AcademicTerms_AcademicTermId" FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id") ON DELETE RESTRICT);""",
        """CREATE INDEX "IX_EvaluationSetups_AcademicTermId_Status" ON "EvaluationSetups" ("AcademicTermId", "Status");""",
        """CREATE TABLE "EvaluationDimensions" ("Id" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, "EvaluationSetupId" TEXT NOT NULL, "Name" TEXT NOT NULL, "MaxScore" INTEGER NOT NULL, "SortOrder" INTEGER NOT NULL, CONSTRAINT "PK_EvaluationDimensions" PRIMARY KEY ("Id"), CONSTRAINT "FK_EvaluationDimensions_EvaluationSetups_EvaluationSetupId" FOREIGN KEY ("EvaluationSetupId") REFERENCES "EvaluationSetups" ("Id") ON DELETE CASCADE);""",
        """CREATE INDEX "IX_EvaluationDimensions_EvaluationSetupId_SortOrder" ON "EvaluationDimensions" ("EvaluationSetupId", "SortOrder");""",
        """CREATE TABLE "EvaluationRecords" ("Id" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, "EvaluationSetupId" TEXT NOT NULL, "StudentId" TEXT NOT NULL, "TeachingTaskId" TEXT NOT NULL, "SubmittedAt" TEXT NULL, CONSTRAINT "PK_EvaluationRecords" PRIMARY KEY ("Id"), CONSTRAINT "FK_EvaluationRecords_EvaluationSetups_EvaluationSetupId" FOREIGN KEY ("EvaluationSetupId") REFERENCES "EvaluationSetups" ("Id") ON DELETE RESTRICT, CONSTRAINT "FK_EvaluationRecords_Students_StudentId" FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT, CONSTRAINT "FK_EvaluationRecords_TeachingTasks_TeachingTaskId" FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE RESTRICT);""",
        """CREATE UNIQUE INDEX "IX_EvaluationRecords_SetupId_StudentId_TaskId" ON "EvaluationRecords" ("EvaluationSetupId", "StudentId", "TeachingTaskId");""",
        """CREATE TABLE "EvaluationScores" ("EvaluationRecordId" TEXT NOT NULL, "EvaluationDimensionId" TEXT NOT NULL, "Score" INTEGER NOT NULL, CONSTRAINT "PK_EvaluationScores" PRIMARY KEY ("EvaluationRecordId", "EvaluationDimensionId"), CONSTRAINT "FK_EvaluationScores_EvaluationRecords_EvaluationRecordId" FOREIGN KEY ("EvaluationRecordId") REFERENCES "EvaluationRecords" ("Id") ON DELETE CASCADE, CONSTRAINT "FK_EvaluationScores_EvaluationDimensions_EvaluationDimensionId" FOREIGN KEY ("EvaluationDimensionId") REFERENCES "EvaluationDimensions" ("Id") ON DELETE RESTRICT);""",
    ];

    private const string TeachingEvaluationClosedLoopMigration = "TeachingEvaluationClosedLoop";

    private static readonly string[] TeachingEvaluationClosedLoopStatements =
    [
        """CREATE TABLE "TeachingObservationEvaluations" ("Id" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, "AcademicTermId" TEXT NOT NULL, "TeachingTaskId" TEXT NOT NULL, "EvaluatorUserId" TEXT NOT NULL, "Source" TEXT NOT NULL, "Score" INTEGER NOT NULL, "Strengths" TEXT NOT NULL, "Issues" TEXT NOT NULL, "Recommendation" TEXT NOT NULL, "SubmittedAt" TEXT NOT NULL, CONSTRAINT "PK_TeachingObservationEvaluations" PRIMARY KEY ("Id"), CONSTRAINT "FK_TeachingObservationEvaluations_AcademicTerms_AcademicTermId" FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id") ON DELETE RESTRICT, CONSTRAINT "FK_TeachingObservationEvaluations_TeachingTasks_TeachingTaskId" FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE RESTRICT);""",
        """CREATE INDEX "IX_TeachingObservationEvaluations_AcademicTermId_TeachingTaskId_Source" ON "TeachingObservationEvaluations" ("AcademicTermId", "TeachingTaskId", "Source");""",
        """CREATE UNIQUE INDEX "IX_TeachingObservationEvaluations_TeachingTaskId_EvaluatorUserId_Source" ON "TeachingObservationEvaluations" ("TeachingTaskId", "EvaluatorUserId", "Source");""",
        """CREATE TABLE "TeachingImprovementPlans" ("Id" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, "AcademicTermId" TEXT NOT NULL, "TeachingTaskId" TEXT NOT NULL, "TeacherId" TEXT NOT NULL, "ProblemSummary" TEXT NOT NULL, "Actions" TEXT NOT NULL, "DueDate" TEXT NULL, "Status" TEXT NOT NULL, "SubmittedAt" TEXT NULL, CONSTRAINT "PK_TeachingImprovementPlans" PRIMARY KEY ("Id"), CONSTRAINT "FK_TeachingImprovementPlans_AcademicTerms_AcademicTermId" FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id") ON DELETE RESTRICT, CONSTRAINT "FK_TeachingImprovementPlans_Teachers_TeacherId" FOREIGN KEY ("TeacherId") REFERENCES "Teachers" ("Id") ON DELETE RESTRICT, CONSTRAINT "FK_TeachingImprovementPlans_TeachingTasks_TeachingTaskId" FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE RESTRICT);""",
        """CREATE INDEX "IX_TeachingImprovementPlans_AcademicTermId_TeacherId_Status" ON "TeachingImprovementPlans" ("AcademicTermId", "TeacherId", "Status");""",
        """CREATE UNIQUE INDEX "IX_TeachingImprovementPlans_TeachingTaskId_TeacherId" ON "TeachingImprovementPlans" ("TeachingTaskId", "TeacherId");""",
        """CREATE TABLE "TeachingImprovementReviews" ("Id" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, "TeachingImprovementPlanId" TEXT NOT NULL, "ReviewerUserId" TEXT NOT NULL, "IsApproved" INTEGER NOT NULL, "Comment" TEXT NOT NULL, "ReviewedAt" TEXT NOT NULL, CONSTRAINT "PK_TeachingImprovementReviews" PRIMARY KEY ("Id"), CONSTRAINT "FK_TeachingImprovementReviews_TeachingImprovementPlans_TeachingImprovementPlanId" FOREIGN KEY ("TeachingImprovementPlanId") REFERENCES "TeachingImprovementPlans" ("Id") ON DELETE CASCADE);""",
        """CREATE INDEX "IX_TeachingImprovementReviews_TeachingImprovementPlanId_ReviewedAt" ON "TeachingImprovementReviews" ("TeachingImprovementPlanId", "ReviewedAt");"""
    ];

    private static readonly string[] AcademicRiskDispositionWorkflowStatements =
    [
        """CREATE TABLE "AcademicRiskCases" ("Id" TEXT NOT NULL CONSTRAINT "PK_AcademicRiskCases" PRIMARY KEY, "WarningRecordId" TEXT NOT NULL, "StudentId" TEXT NOT NULL, "AssignedCounselorUserId" TEXT NOT NULL, "Status" INTEGER NOT NULL, "FollowUpDueDate" TEXT NOT NULL, "ReviewDate" TEXT NULL, "TaskCompletedAt" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_AcademicRiskCases_WarningRecords" FOREIGN KEY ("WarningRecordId") REFERENCES "WarningRecords" ("Id") ON DELETE CASCADE, CONSTRAINT "FK_AcademicRiskCases_Students" FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT, CONSTRAINT "FK_AcademicRiskCases_AspNetUsers" FOREIGN KEY ("AssignedCounselorUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT);""",
        """CREATE UNIQUE INDEX "IX_AcademicRiskCases_WarningRecordId" ON "AcademicRiskCases" ("WarningRecordId");""",
        """CREATE INDEX "IX_AcademicRiskCases_AssignedCounselorUserId_Status_FollowUpDueDate" ON "AcademicRiskCases" ("AssignedCounselorUserId", "Status", "FollowUpDueDate");""",
        """CREATE INDEX "IX_AcademicRiskCases_StudentId_Status" ON "AcademicRiskCases" ("StudentId", "Status");""",
        """CREATE TABLE "AcademicRiskCaseEntries" ("Id" TEXT NOT NULL CONSTRAINT "PK_AcademicRiskCaseEntries" PRIMARY KEY, "AcademicRiskCaseId" TEXT NOT NULL, "Type" INTEGER NOT NULL, "Content" TEXT NOT NULL, "OccurredAt" TEXT NOT NULL, "RecordedByUserId" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_AcademicRiskCaseEntries_AcademicRiskCases" FOREIGN KEY ("AcademicRiskCaseId") REFERENCES "AcademicRiskCases" ("Id") ON DELETE CASCADE, CONSTRAINT "FK_AcademicRiskCaseEntries_AspNetUsers" FOREIGN KEY ("RecordedByUserId") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT);""",
        """CREATE INDEX "IX_AcademicRiskCaseEntries_AcademicRiskCaseId_OccurredAt" ON "AcademicRiskCaseEntries" ("AcademicRiskCaseId", "OccurredAt");"""
    ];

    private static readonly string[] AcademicCalendarEventsStatements =
    [
        """CREATE TABLE "AcademicCalendarEvents" ("Id" TEXT NOT NULL CONSTRAINT "PK_AcademicCalendarEvents" PRIMARY KEY, "AcademicTermId" TEXT NOT NULL, "Title" TEXT NOT NULL, "Kind" INTEGER NOT NULL, "StartsOn" TEXT NOT NULL, "EndsOn" TEXT NULL, "ReminderDays" INTEGER NOT NULL, "AudienceRoles" TEXT NULL, "Description" TEXT NULL, "IsEnabled" INTEGER NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_AcademicCalendarEvents_AcademicTerms_AcademicTermId" FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id") ON DELETE RESTRICT);""",
        """CREATE INDEX "IX_AcademicCalendarEvents_AcademicTermId_StartsOn" ON "AcademicCalendarEvents" ("AcademicTermId", "StartsOn");""",
        """CREATE INDEX "IX_AcademicCalendarEvents_IsEnabled_StartsOn" ON "AcademicCalendarEvents" ("IsEnabled", "StartsOn");"""
    ];

    private static readonly string[] AcademicCalendarHolidaySyncSourceStatements =
    [
        """ALTER TABLE "AcademicCalendarEvents" ADD COLUMN "Source" INTEGER NOT NULL DEFAULT 1;""",
        """ALTER TABLE "AcademicCalendarEvents" ADD COLUMN "SourceYear" INTEGER NULL;""",
        """ALTER TABLE "AcademicCalendarEvents" ADD COLUMN "IsOffDay" INTEGER NULL;""",
        """CREATE INDEX IF NOT EXISTS "IX_AcademicCalendarEvents_AcademicTermId_Source_SourceYear_StartsOn" ON "AcademicCalendarEvents" ("AcademicTermId", "Source", "SourceYear", "StartsOn");"""
    ];

    private static readonly string[] TeachingMonitoringWorkflowStatements =
    [
        """
        CREATE TABLE "TeachingMonitoringSettings" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_TeachingMonitoringSettings" PRIMARY KEY,
            "AcademicTermId" TEXT NOT NULL,
            "GradeDeadline" TEXT NOT NULL,
            "ExperimentGradeDeadline" TEXT NOT NULL,
            "ReminderCooldownHours" INTEGER NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_TeachingMonitoringSettings_AcademicTerms_AcademicTermId" FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id") ON DELETE CASCADE
        );
        """,
        """CREATE UNIQUE INDEX "IX_TeachingMonitoringSettings_AcademicTermId" ON "TeachingMonitoringSettings" ("AcademicTermId");""",
        """
        CREATE TABLE "TeachingMonitoringReminders" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_TeachingMonitoringReminders" PRIMARY KEY,
            "TeachingTaskId" TEXT NOT NULL,
            "Kind" INTEGER NOT NULL,
            "SentByUserId" TEXT NOT NULL,
            "SentAt" TEXT NOT NULL,
            "Message" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_TeachingMonitoringReminders_TeachingTasks_TeachingTaskId" FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE CASCADE
        );
        """,
        """CREATE INDEX "IX_TeachingMonitoringReminders_TeachingTaskId_Kind_SentAt" ON "TeachingMonitoringReminders" ("TeachingTaskId", "Kind", "SentAt");"""
    ];
}
