using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private static readonly string[] SchedulesStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "SchedulePlans" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_SchedulePlans" PRIMARY KEY,
            "AcademicTermId" TEXT NOT NULL,
            "Name" TEXT NOT NULL,
            "Version" TEXT NOT NULL,
            "Status" INTEGER NOT NULL,
            "Notes" TEXT NULL,
            "PublishedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_SchedulePlans_AcademicTerms_AcademicTermId"
                FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_SchedulePlans_AcademicTermId_Version"
            ON "SchedulePlans" ("AcademicTermId", "Version");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_SchedulePlans_AcademicTermId_Status"
            ON "SchedulePlans" ("AcademicTermId", "Status");
        """,
        """
        CREATE TABLE IF NOT EXISTS "ScheduleEntries" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ScheduleEntries" PRIMARY KEY,
            "SchedulePlanId" TEXT NOT NULL,
            "TeachingTaskId" TEXT NOT NULL,
            "ClassroomId" TEXT NOT NULL,
            "DayOfWeek" INTEGER NOT NULL,
            "StartPeriod" INTEGER NOT NULL,
            "PeriodCount" INTEGER NOT NULL,
            "StartWeek" INTEGER NOT NULL,
            "EndWeek" INTEGER NOT NULL,
            "WeekPattern" INTEGER NOT NULL,
            "Notes" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_ScheduleEntries_SchedulePlans_SchedulePlanId"
                FOREIGN KEY ("SchedulePlanId") REFERENCES "SchedulePlans" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_ScheduleEntries_TeachingTasks_TeachingTaskId"
                FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_ScheduleEntries_Classrooms_ClassroomId"
                FOREIGN KEY ("ClassroomId") REFERENCES "Classrooms" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_ScheduleEntries_SchedulePlanId_DayOfWeek_StartPeriod"
            ON "ScheduleEntries" ("SchedulePlanId", "DayOfWeek", "StartPeriod");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_ScheduleEntries_TeachingTaskId"
            ON "ScheduleEntries" ("TeachingTaskId");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_ScheduleEntries_ClassroomId"
            ON "ScheduleEntries" ("ClassroomId");
        """
    ];

    private static readonly string[] SchedulingOptimizationStatements =
    [
        """
        CREATE TABLE "ScheduleEntries_New" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ScheduleEntries" PRIMARY KEY,
            "SchedulePlanId" TEXT NOT NULL,
            "TeachingTaskId" TEXT NOT NULL,
            "ClassroomId" TEXT NULL,
            "DayOfWeek" INTEGER NOT NULL,
            "StartPeriod" INTEGER NOT NULL,
            "PeriodCount" INTEGER NOT NULL,
            "StartWeek" INTEGER NOT NULL,
            "EndWeek" INTEGER NOT NULL,
            "WeekPattern" INTEGER NOT NULL,
            "Notes" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_ScheduleEntries_SchedulePlans_SchedulePlanId"
                FOREIGN KEY ("SchedulePlanId") REFERENCES "SchedulePlans" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_ScheduleEntries_TeachingTasks_TeachingTaskId"
                FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id")
                ON DELETE RESTRICT,
            CONSTRAINT "FK_ScheduleEntries_Classrooms_ClassroomId"
                FOREIGN KEY ("ClassroomId") REFERENCES "Classrooms" ("Id")
                ON DELETE SET NULL
        );
        """,
        """
        INSERT INTO "ScheduleEntries_New"
        SELECT "Id", "SchedulePlanId", "TeachingTaskId", "ClassroomId",
               "DayOfWeek", "StartPeriod", "PeriodCount", "StartWeek", "EndWeek",
               "WeekPattern", "Notes", "CreatedAt", "UpdatedAt"
        FROM "ScheduleEntries";
        """,
        """DROP TABLE "ScheduleEntries";""",
        """ALTER TABLE "ScheduleEntries_New" RENAME TO "ScheduleEntries";""",
        """
        CREATE INDEX "IX_ScheduleEntries_SchedulePlanId_DayOfWeek_StartPeriod"
            ON "ScheduleEntries" ("SchedulePlanId", "DayOfWeek", "StartPeriod");
        """,
        """
        CREATE INDEX "IX_ScheduleEntries_TeachingTaskId"
            ON "ScheduleEntries" ("TeachingTaskId");
        """,
        """
        CREATE INDEX "IX_ScheduleEntries_ClassroomId"
            ON "ScheduleEntries" ("ClassroomId");
        """,
        """
        CREATE TABLE "ScheduleTimeSlots" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ScheduleTimeSlots" PRIMARY KEY,
            "AcademicTermId" TEXT NOT NULL,
            "PeriodNumber" INTEGER NOT NULL,
            "Name" TEXT NOT NULL,
            "StartsAt" TEXT NOT NULL,
            "EndsAt" TEXT NOT NULL,
            "IsEnabled" INTEGER NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_ScheduleTimeSlots_AcademicTerms_AcademicTermId"
                FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id")
                ON DELETE CASCADE
        );
        """,
        """
        CREATE UNIQUE INDEX "IX_ScheduleTimeSlots_AcademicTermId_PeriodNumber"
            ON "ScheduleTimeSlots" ("AcademicTermId", "PeriodNumber");
        """,
        """
        CREATE TABLE "TeachingTaskScheduleConstraints" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_TeachingTaskScheduleConstraints" PRIMARY KEY,
            "TeachingTaskId" TEXT NOT NULL,
            "RequiresClassroom" INTEGER NOT NULL,
            "RequiredCampusId" TEXT NULL,
            "RequiredBuildingId" TEXT NULL,
            "AllowedDayOfWeeks" TEXT NULL,
            "EarliestPeriod" INTEGER NULL,
            "LatestPeriod" INTEGER NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_TeachingTaskScheduleConstraints_TeachingTasks_TeachingTaskId"
                FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_TeachingTaskScheduleConstraints_Campuses_RequiredCampusId"
                FOREIGN KEY ("RequiredCampusId") REFERENCES "Campuses" ("Id")
                ON DELETE RESTRICT,
            CONSTRAINT "FK_TeachingTaskScheduleConstraints_Buildings_RequiredBuildingId"
                FOREIGN KEY ("RequiredBuildingId") REFERENCES "Buildings" ("Id")
                ON DELETE RESTRICT
        );
        """,
        """
        CREATE UNIQUE INDEX "IX_TeachingTaskScheduleConstraints_TeachingTaskId"
            ON "TeachingTaskScheduleConstraints" ("TeachingTaskId");
        """,
        """
        CREATE INDEX "IX_TeachingTaskScheduleConstraints_RequiredCampusId"
            ON "TeachingTaskScheduleConstraints" ("RequiredCampusId");
        """,
        """
        CREATE INDEX "IX_TeachingTaskScheduleConstraints_RequiredBuildingId"
            ON "TeachingTaskScheduleConstraints" ("RequiredBuildingId");
        """,
        """
        CREATE TABLE "TeachingTaskAllowedClassrooms" (
            "TeachingTaskScheduleConstraintId" TEXT NOT NULL,
            "ClassroomId" TEXT NOT NULL,
            CONSTRAINT "PK_TeachingTaskAllowedClassrooms"
                PRIMARY KEY ("TeachingTaskScheduleConstraintId", "ClassroomId"),
            CONSTRAINT "FK_TeachingTaskAllowedClassrooms_Constraints"
                FOREIGN KEY ("TeachingTaskScheduleConstraintId")
                REFERENCES "TeachingTaskScheduleConstraints" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_TeachingTaskAllowedClassrooms_Classrooms_ClassroomId"
                FOREIGN KEY ("ClassroomId") REFERENCES "Classrooms" ("Id")
                ON DELETE RESTRICT
        );
        """,
        """
        CREATE INDEX "IX_TeachingTaskAllowedClassrooms_ClassroomId"
            ON "TeachingTaskAllowedClassrooms" ("ClassroomId");
        """
    ];

    private static readonly string[] TeacherCourseApplicationStatements =
    [
        """
        ALTER TABLE "TeachingTasks" ADD COLUMN "GenerationBatchCode" TEXT NULL;
        """,
        """
        CREATE TABLE "TeacherCourseApplications" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_TeacherCourseApplications" PRIMARY KEY,
            "AcademicTermId" TEXT NOT NULL,
            "TeacherId" TEXT NOT NULL,
            "CourseId" TEXT NOT NULL,
            "Status" INTEGER NOT NULL,
            "Statement" TEXT NULL,
            "ReviewComment" TEXT NULL,
            "SubmittedAt" TEXT NOT NULL,
            "ReviewedAt" TEXT NULL,
            "ReviewedByUserId" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_TeacherCourseApplications_AcademicTerms"
                FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id")
                ON DELETE RESTRICT,
            CONSTRAINT "FK_TeacherCourseApplications_Teachers"
                FOREIGN KEY ("TeacherId") REFERENCES "Teachers" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_TeacherCourseApplications_Courses"
                FOREIGN KEY ("CourseId") REFERENCES "Courses" ("Id")
                ON DELETE RESTRICT,
            CONSTRAINT "FK_TeacherCourseApplications_ReviewedBy"
                FOREIGN KEY ("ReviewedByUserId") REFERENCES "AspNetUsers" ("Id")
                ON DELETE SET NULL
        );
        """,
        """
        CREATE UNIQUE INDEX "IX_TeacherCourseApplications_Term_Teacher_Course"
            ON "TeacherCourseApplications" ("AcademicTermId", "TeacherId", "CourseId");
        """,
        """
        CREATE INDEX "IX_TeacherCourseApplications_Status_AcademicTermId"
            ON "TeacherCourseApplications" ("Status", "AcademicTermId");
        """,
        """
        CREATE INDEX "IX_TeacherCourseApplications_TeacherId"
            ON "TeacherCourseApplications" ("TeacherId");
        """,
        """
        CREATE INDEX "IX_TeacherCourseApplications_CourseId"
            ON "TeacherCourseApplications" ("CourseId");
        """,
        """
        CREATE INDEX "IX_TeacherCourseApplications_ReviewedByUserId"
            ON "TeacherCourseApplications" ("ReviewedByUserId");
        """
    ];

    private static readonly string[] AutomaticScheduleJobStatements =
    [
        """
        CREATE TABLE "AutomaticScheduleJobs" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_AutomaticScheduleJobs" PRIMARY KEY,
            "SchedulePlanId" TEXT NOT NULL,
            "ActiveSchedulePlanId" TEXT NULL,
            "RequestedByUserId" TEXT NULL,
            "Status" INTEGER NOT NULL,
            "TotalTasks" INTEGER NOT NULL,
            "ProcessedTasks" INTEGER NOT NULL,
            "CreatedEntries" INTEGER NOT NULL,
            "CompletedTasks" INTEGER NOT NULL,
            "MessagesJson" TEXT NULL,
            "ErrorMessage" TEXT NULL,
            "StartedAt" TEXT NULL,
            "CompletedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_AutomaticScheduleJobs_SchedulePlans"
                FOREIGN KEY ("SchedulePlanId") REFERENCES "SchedulePlans" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_AutomaticScheduleJobs_RequestedBy"
                FOREIGN KEY ("RequestedByUserId") REFERENCES "AspNetUsers" ("Id")
                ON DELETE SET NULL
        );
        """,
        """
        CREATE UNIQUE INDEX "IX_AutomaticScheduleJobs_ActiveSchedulePlanId"
            ON "AutomaticScheduleJobs" ("ActiveSchedulePlanId");
        """,
        """
        CREATE INDEX "IX_AutomaticScheduleJobs_SchedulePlanId_CreatedAt"
            ON "AutomaticScheduleJobs" ("SchedulePlanId", "CreatedAt");
        """,
        """
        CREATE INDEX "IX_AutomaticScheduleJobs_Status_CreatedAt"
            ON "AutomaticScheduleJobs" ("Status", "CreatedAt");
        """,
        """
        CREATE INDEX "IX_AutomaticScheduleJobs_RequestedByUserId"
            ON "AutomaticScheduleJobs" ("RequestedByUserId");
        """
    ];

    private static readonly string[] TeachingTaskSchedulingModeStatements =
    [
        """
        ALTER TABLE "TeachingTasks"
        ADD COLUMN "SchedulingMode" INTEGER NOT NULL DEFAULT 1;
        """
    ];

    private static readonly string[] SchedulePublishJobStatements =
    [
        """
        CREATE TABLE "SchedulePublishJobs" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_SchedulePublishJobs" PRIMARY KEY,
            "SchedulePlanId" TEXT NOT NULL,
            "AcademicTermId" TEXT NOT NULL,
            "ActiveAcademicTermId" TEXT NULL,
            "RequestedByUserId" TEXT NULL,
            "Status" INTEGER NOT NULL,
            "TotalSteps" INTEGER NOT NULL,
            "CompletedSteps" INTEGER NOT NULL,
            "CurrentStep" TEXT NULL,
            "ErrorMessage" TEXT NULL,
            "StartedAt" TEXT NULL,
            "CompletedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_SchedulePublishJobs_SchedulePlans"
                FOREIGN KEY ("SchedulePlanId") REFERENCES "SchedulePlans" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_SchedulePublishJobs_RequestedBy"
                FOREIGN KEY ("RequestedByUserId") REFERENCES "AspNetUsers" ("Id")
                ON DELETE SET NULL
        );
        """,
        """
        CREATE UNIQUE INDEX "IX_SchedulePublishJobs_ActiveAcademicTermId"
            ON "SchedulePublishJobs" ("ActiveAcademicTermId");
        """,
        """
        CREATE INDEX "IX_SchedulePublishJobs_SchedulePlanId_CreatedAt"
            ON "SchedulePublishJobs" ("SchedulePlanId", "CreatedAt");
        """,
        """
        CREATE INDEX "IX_SchedulePublishJobs_Status_CreatedAt"
            ON "SchedulePublishJobs" ("Status", "CreatedAt");
        """,
        """
        CREATE INDEX "IX_SchedulePublishJobs_RequestedByUserId"
            ON "SchedulePublishJobs" ("RequestedByUserId");
        """
    ];

    private static readonly string[] ScheduleOptimizationSettingsStatements =
    [
        """
        CREATE TABLE "ScheduleOptimizationSettings" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ScheduleOptimizationSettings" PRIMARY KEY,
            "AcademicTermId" TEXT NOT NULL,
            "TeacherSameDayWeight" INTEGER NOT NULL,
            "ClassSameDayWeight" INTEGER NOT NULL,
            "ClassGapWeight" INTEGER NOT NULL,
            "ConsecutiveClassWeight" INTEGER NOT NULL,
            "EarlyPeriodPenalty" INTEGER NOT NULL,
            "LatePeriodPenalty" INTEGER NOT NULL,
            "RoomCapacityWasteWeight" INTEGER NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_ScheduleOptimizationSettings_AcademicTerms_AcademicTermId"
                FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id")
                ON DELETE CASCADE
        );
        """,
        "CREATE UNIQUE INDEX \"IX_ScheduleOptimizationSettings_AcademicTermId\" ON \"ScheduleOptimizationSettings\" (\"AcademicTermId\");"
    ];

    private static readonly string[] ScheduleGeneticPreferencesStatements =
    [
        "ALTER TABLE \"TeachingTaskScheduleConstraints\" ADD COLUMN \"PreferredDayOfWeeks\" TEXT NULL;",
        "ALTER TABLE \"TeachingTaskScheduleConstraints\" ADD COLUMN \"PreferredEarliestPeriod\" INTEGER NULL;",
        "ALTER TABLE \"TeachingTaskScheduleConstraints\" ADD COLUMN \"PreferredLatestPeriod\" INTEGER NULL;",
        "ALTER TABLE \"ScheduleOptimizationSettings\" ADD COLUMN \"CoursePreferenceWeight\" INTEGER NOT NULL DEFAULT 180;"
    ];

    private static readonly string[] ScheduleGeneticSearchSettingsStatements =
    [
        "ALTER TABLE \"ScheduleOptimizationSettings\" ADD COLUMN \"GeneticPopulationSize\" INTEGER NOT NULL DEFAULT 32;",
        "ALTER TABLE \"ScheduleOptimizationSettings\" ADD COLUMN \"GeneticGenerationCount\" INTEGER NOT NULL DEFAULT 80;",
        "ALTER TABLE \"ScheduleOptimizationSettings\" ADD COLUMN \"GeneticMutationRatePercent\" INTEGER NOT NULL DEFAULT 12;"
    ];

    private static readonly string[] AutomaticScheduleGeneticProgressStatements =
    [
        "ALTER TABLE \"AutomaticScheduleJobs\" ADD COLUMN \"CurrentGeneration\" INTEGER NOT NULL DEFAULT 0;",
        "ALTER TABLE \"AutomaticScheduleJobs\" ADD COLUMN \"TotalGenerations\" INTEGER NOT NULL DEFAULT 0;"
    ];

    private static readonly string[] ClassroomFloorAccessibilityStatements =
    [
        "ALTER TABLE \"Classrooms\" ADD COLUMN \"Floor\" INTEGER NOT NULL DEFAULT 1;"
    ];
}
