using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private static readonly string[] ExperimentManagementStatements =
    [
        """
        CREATE TABLE "ExperimentProjects" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ExperimentProjects" PRIMARY KEY,
            "TeachingTaskId" TEXT NOT NULL,
            "Code" TEXT NOT NULL,
            "Name" TEXT NOT NULL,
            "ArrangementMode" INTEGER NOT NULL,
            "Description" TEXT NULL,
            "Requirements" TEXT NULL,
            "StartDate" TEXT NOT NULL,
            "EndDate" TEXT NOT NULL,
            "Status" INTEGER NOT NULL,
            "PublishedAt" TEXT NULL,
            "ClosedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_ExperimentProjects_TeachingTasks_TeachingTaskId"
                FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id")
                ON DELETE RESTRICT
        );
        """,
        """
        CREATE UNIQUE INDEX "IX_ExperimentProjects_TeachingTaskId_Code"
        ON "ExperimentProjects" ("TeachingTaskId", "Code");
        """,
        """
        CREATE INDEX "IX_ExperimentProjects_Status_StartDate_EndDate"
        ON "ExperimentProjects" ("Status", "StartDate", "EndDate");
        """,
        """
        CREATE TABLE "ExperimentSessions" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ExperimentSessions" PRIMARY KEY,
            "ExperimentProjectId" TEXT NOT NULL,
            "ClassroomId" TEXT NOT NULL,
            "SessionDate" TEXT NOT NULL,
            "StartPeriod" INTEGER NOT NULL,
            "PeriodCount" INTEGER NOT NULL,
            "Capacity" INTEGER NOT NULL,
            "ReservedCount" INTEGER NOT NULL,
            "Notes" TEXT NULL,
            "Status" INTEGER NOT NULL,
            "CancelledAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_ExperimentSessions_ExperimentProjects_ExperimentProjectId"
                FOREIGN KEY ("ExperimentProjectId")
                REFERENCES "ExperimentProjects" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_ExperimentSessions_Classrooms_ClassroomId"
                FOREIGN KEY ("ClassroomId") REFERENCES "Classrooms" ("Id")
                ON DELETE RESTRICT
        );
        """,
        """
        CREATE INDEX "IX_ExperimentSessions_ExperimentProjectId_SessionDate_StartPeriod"
        ON "ExperimentSessions" (
            "ExperimentProjectId",
            "SessionDate",
            "StartPeriod"
        );
        """,
        """
        CREATE INDEX "IX_ExperimentSessions_ClassroomId_SessionDate_Status_StartPeriod"
        ON "ExperimentSessions" (
            "ClassroomId",
            "SessionDate",
            "Status",
            "StartPeriod"
        );
        """,
        """
        CREATE TABLE "ExperimentBookings" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ExperimentBookings" PRIMARY KEY,
            "ExperimentProjectId" TEXT NOT NULL,
            "ExperimentSessionId" TEXT NOT NULL,
            "StudentId" TEXT NOT NULL,
            "Status" INTEGER NOT NULL,
            "BookedAt" TEXT NOT NULL,
            "CancelledAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_ExperimentBookings_ExperimentProjects_ExperimentProjectId"
                FOREIGN KEY ("ExperimentProjectId")
                REFERENCES "ExperimentProjects" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_ExperimentBookings_ExperimentSessions_ExperimentSessionId"
                FOREIGN KEY ("ExperimentSessionId")
                REFERENCES "ExperimentSessions" ("Id")
                ON DELETE RESTRICT,
            CONSTRAINT "FK_ExperimentBookings_Students_StudentId"
                FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id")
                ON DELETE RESTRICT
        );
        """,
        """
        CREATE UNIQUE INDEX "IX_ExperimentBookings_ExperimentProjectId_StudentId"
        ON "ExperimentBookings" ("ExperimentProjectId", "StudentId");
        """,
        """
        CREATE INDEX "IX_ExperimentBookings_ExperimentSessionId_Status_BookedAt"
        ON "ExperimentBookings" (
            "ExperimentSessionId",
            "Status",
            "BookedAt"
        );
        """
    ];

    private static readonly string[] ExperimentGradeItemSourceStatements =
    [
        """
        ALTER TABLE "GradeItems"
        ADD "SourceType" INTEGER NOT NULL DEFAULT 1;
        """,
        """
        ALTER TABLE "GradeItems"
        ADD "SourceSnapshotAt" TEXT NULL;
        """
    ];

    private static readonly string[] ExperimentGradeManagementStatements =
    [
        """
        CREATE TABLE "ExperimentGradeSheets" (
            "Id" TEXT NOT NULL
                CONSTRAINT "PK_ExperimentGradeSheets" PRIMARY KEY,
            "ExperimentProjectId" TEXT NOT NULL,
            "ContributionWeight" TEXT NOT NULL,
            "PassScore" TEXT NOT NULL,
            "Status" INTEGER NOT NULL,
            "ReviewComment" TEXT NULL,
            "SubmittedAt" TEXT NULL,
            "ReviewedAt" TEXT NULL,
            "PublishedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_ExperimentGradeSheets_ExperimentProjects_ExperimentProjectId"
                FOREIGN KEY ("ExperimentProjectId")
                REFERENCES "ExperimentProjects" ("Id")
                ON DELETE CASCADE
        );
        """,
        """
        CREATE UNIQUE INDEX "IX_ExperimentGradeSheets_ExperimentProjectId"
        ON "ExperimentGradeSheets" ("ExperimentProjectId");
        """,
        """
        CREATE TABLE "ExperimentGradeItems" (
            "Id" TEXT NOT NULL
                CONSTRAINT "PK_ExperimentGradeItems" PRIMARY KEY,
            "ExperimentGradeSheetId" TEXT NOT NULL,
            "Name" TEXT NOT NULL,
            "Kind" INTEGER NOT NULL,
            "Weight" TEXT NOT NULL,
            "SortOrder" INTEGER NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_ExperimentGradeItems_ExperimentGradeSheets_ExperimentGradeSheetId"
                FOREIGN KEY ("ExperimentGradeSheetId")
                REFERENCES "ExperimentGradeSheets" ("Id")
                ON DELETE CASCADE
        );
        """,
        """
        CREATE INDEX "IX_ExperimentGradeItems_ExperimentGradeSheetId_SortOrder"
        ON "ExperimentGradeItems" ("ExperimentGradeSheetId", "SortOrder");
        """,
        """
        CREATE TABLE "ExperimentGradeRecords" (
            "Id" TEXT NOT NULL
                CONSTRAINT "PK_ExperimentGradeRecords" PRIMARY KEY,
            "ExperimentGradeSheetId" TEXT NOT NULL,
            "StudentId" TEXT NOT NULL,
            "ExperimentSessionId" TEXT NULL,
            "ParticipationStatus" INTEGER NOT NULL,
            "TotalScore" TEXT NULL,
            "IsPassed" INTEGER NULL,
            "SafetyViolation" INTEGER NOT NULL,
            "AttemptNumber" INTEGER NOT NULL,
            "SubmissionReference" TEXT NULL,
            "SubmittedAt" TEXT NULL,
            "IsLate" INTEGER NOT NULL,
            "TeacherComment" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_ExperimentGradeRecords_ExperimentGradeSheets_ExperimentGradeSheetId"
                FOREIGN KEY ("ExperimentGradeSheetId")
                REFERENCES "ExperimentGradeSheets" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_ExperimentGradeRecords_Students_StudentId"
                FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id")
                ON DELETE RESTRICT,
            CONSTRAINT "FK_ExperimentGradeRecords_ExperimentSessions_ExperimentSessionId"
                FOREIGN KEY ("ExperimentSessionId")
                REFERENCES "ExperimentSessions" ("Id")
                ON DELETE RESTRICT
        );
        """,
        """
        CREATE UNIQUE INDEX "IX_ExperimentGradeRecords_ExperimentGradeSheetId_StudentId"
        ON "ExperimentGradeRecords" ("ExperimentGradeSheetId", "StudentId");
        """,
        """
        CREATE INDEX "IX_ExperimentGradeRecords_StudentId"
        ON "ExperimentGradeRecords" ("StudentId");
        """,
        """
        CREATE INDEX "IX_ExperimentGradeRecords_ExperimentSessionId"
        ON "ExperimentGradeRecords" ("ExperimentSessionId");
        """,
        """
        CREATE TABLE "ExperimentGradeItemScores" (
            "ExperimentGradeRecordId" TEXT NOT NULL,
            "ExperimentGradeItemId" TEXT NOT NULL,
            "Score" TEXT NULL,
            "Comment" TEXT NULL,
            CONSTRAINT "PK_ExperimentGradeItemScores"
                PRIMARY KEY (
                    "ExperimentGradeRecordId",
                    "ExperimentGradeItemId"
                ),
            CONSTRAINT "FK_ExperimentGradeItemScores_ExperimentGradeRecords_ExperimentGradeRecordId"
                FOREIGN KEY ("ExperimentGradeRecordId")
                REFERENCES "ExperimentGradeRecords" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_ExperimentGradeItemScores_ExperimentGradeItems_ExperimentGradeItemId"
                FOREIGN KEY ("ExperimentGradeItemId")
                REFERENCES "ExperimentGradeItems" ("Id")
                ON DELETE CASCADE
        );
        """,
        """
        CREATE INDEX "IX_ExperimentGradeItemScores_ExperimentGradeItemId"
        ON "ExperimentGradeItemScores" ("ExperimentGradeItemId");
        """
    ];

    private static readonly string[] IntegratedExperimentSchedulingStatements =
    [
        """
        ALTER TABLE "ScheduleEntries"
        ADD COLUMN "Kind" INTEGER NOT NULL DEFAULT 1;
        """
    ];

    private static readonly string[] ExperimentCourseGradesStatements =
    [
        """
        CREATE TABLE "ExperimentCourseGrades" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ExperimentCourseGrades" PRIMARY KEY,
            "TeachingTaskId" TEXT NOT NULL,
            "StudentId" TEXT NOT NULL,
            "WeightedAverageScore" TEXT NULL,
            "TotalWeight" TEXT NOT NULL,
            "PublishedProjectCount" INTEGER NOT NULL,
            "RefreshedAt" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_ExperimentCourseGrades_TeachingTasks_TeachingTaskId"
                FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_ExperimentCourseGrades_Students_StudentId"
                FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT
        );
        """,
        """CREATE INDEX "IX_ExperimentCourseGrades_StudentId" ON "ExperimentCourseGrades" ("StudentId");""",
        """CREATE UNIQUE INDEX "IX_ExperimentCourseGrades_TeachingTaskId_StudentId" ON "ExperimentCourseGrades" ("TeachingTaskId", "StudentId");""",
        """
        INSERT INTO "ExperimentCourseGrades"
            ("Id", "TeachingTaskId", "StudentId", "WeightedAverageScore",
             "TotalWeight", "PublishedProjectCount", "RefreshedAt",
             "CreatedAt", "UpdatedAt")
        SELECT
            lower(hex(randomblob(4))) || '-' || lower(hex(randomblob(2))) || '-' ||
            '4' || substr(lower(hex(randomblob(2))), 2) || '-' ||
            substr('89ab', abs(random()) % 4 + 1, 1) ||
            substr(lower(hex(randomblob(2))), 2) || '-' || lower(hex(randomblob(6))),
            project."TeachingTaskId",
            record."StudentId",
            CASE
                WHEN COUNT(*) = (
                    SELECT COUNT(*)
                    FROM "ExperimentGradeSheets" AS all_sheet
                    INNER JOIN "ExperimentProjects" AS all_project
                        ON all_project."Id" = all_sheet."ExperimentProjectId"
                    WHERE all_sheet."Status" = 4
                      AND all_project."TeachingTaskId" = project."TeachingTaskId")
                 AND SUM(CASE WHEN record."TotalScore" IS NULL THEN 1 ELSE 0 END) = 0
                THEN ROUND(
                    SUM(record."TotalScore" * sheet."ContributionWeight") /
                    SUM(sheet."ContributionWeight"), 1)
                ELSE NULL
            END,
            (
                SELECT COALESCE(SUM(all_sheet."ContributionWeight"), 0)
                FROM "ExperimentGradeSheets" AS all_sheet
                INNER JOIN "ExperimentProjects" AS all_project
                    ON all_project."Id" = all_sheet."ExperimentProjectId"
                WHERE all_sheet."Status" = 4
                  AND all_project."TeachingTaskId" = project."TeachingTaskId"),
            (
                SELECT COUNT(*)
                FROM "ExperimentGradeSheets" AS all_sheet
                INNER JOIN "ExperimentProjects" AS all_project
                    ON all_project."Id" = all_sheet."ExperimentProjectId"
                WHERE all_sheet."Status" = 4
                  AND all_project."TeachingTaskId" = project."TeachingTaskId"),
            strftime('%Y-%m-%d %H:%M:%f', 'now'),
            strftime('%Y-%m-%d %H:%M:%f', 'now'),
            strftime('%Y-%m-%d %H:%M:%f', 'now')
        FROM "ExperimentGradeRecords" AS record
        INNER JOIN "ExperimentGradeSheets" AS sheet
            ON sheet."Id" = record."ExperimentGradeSheetId"
        INNER JOIN "ExperimentProjects" AS project
            ON project."Id" = sheet."ExperimentProjectId"
        WHERE sheet."Status" = 4
        GROUP BY project."TeachingTaskId", record."StudentId";
        """
    ];

    private static readonly string[] ExperimentClassroomConstraintStatements =
    [
        """
        CREATE TABLE "TeachingTaskAllowedExperimentClassrooms" (
            "TeachingTaskScheduleConstraintId" TEXT NOT NULL,
            "ClassroomId" TEXT NOT NULL,
            CONSTRAINT "PK_TeachingTaskAllowedExperimentClassrooms"
                PRIMARY KEY ("TeachingTaskScheduleConstraintId", "ClassroomId"),
            CONSTRAINT "FK_TeachingTaskAllowedExperimentClassrooms_Constraints"
                FOREIGN KEY ("TeachingTaskScheduleConstraintId")
                REFERENCES "TeachingTaskScheduleConstraints" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_TeachingTaskAllowedExperimentClassrooms_Classrooms"
                FOREIGN KEY ("ClassroomId") REFERENCES "Classrooms" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        CREATE INDEX "IX_TeachingTaskAllowedExperimentClassrooms_ClassroomId"
        ON "TeachingTaskAllowedExperimentClassrooms" ("ClassroomId");
        """
    ];

    private static readonly string[] SeparateExperimentClassroomScopeStatements =
    [
        """
        ALTER TABLE "TeachingTaskScheduleConstraints"
        ADD COLUMN "ExperimentRequiredCampusId" TEXT NULL;
        """,
        """
        ALTER TABLE "TeachingTaskScheduleConstraints"
        ADD COLUMN "ExperimentRequiredBuildingId" TEXT NULL;
        """,
        """
        CREATE INDEX "IX_TeachingTaskScheduleConstraints_ExperimentRequiredCampusId"
        ON "TeachingTaskScheduleConstraints" ("ExperimentRequiredCampusId");
        """,
        """
        CREATE INDEX "IX_TeachingTaskScheduleConstraints_ExperimentRequiredBuildingId"
        ON "TeachingTaskScheduleConstraints" ("ExperimentRequiredBuildingId");
        """
    ];

    private static readonly string[] SelfScheduledExperimentSelectionStatements =
    [
        "ALTER TABLE \"ExperimentProjects\" ADD COLUMN \"SelectionStartsAt\" TEXT NULL;",
        "ALTER TABLE \"ExperimentProjects\" ADD COLUMN \"SelectionEndsAt\" TEXT NULL;",
        """
        CREATE TABLE "ExperimentSessionInstructors" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ExperimentSessionInstructors" PRIMARY KEY,
            "ExperimentSessionId" TEXT NOT NULL,
            "TeacherId" TEXT NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_ExperimentSessionInstructors_ExperimentSessions_ExperimentSessionId"
                FOREIGN KEY ("ExperimentSessionId") REFERENCES "ExperimentSessions" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_ExperimentSessionInstructors_Teachers_TeacherId"
                FOREIGN KEY ("TeacherId") REFERENCES "Teachers" ("Id") ON DELETE RESTRICT
        );
        """,
        "CREATE UNIQUE INDEX \"IX_ExperimentSessionInstructors_ExperimentSessionId_TeacherId\" ON \"ExperimentSessionInstructors\" (\"ExperimentSessionId\", \"TeacherId\");",
        "CREATE INDEX \"IX_ExperimentSessionInstructors_TeacherId\" ON \"ExperimentSessionInstructors\" (\"TeacherId\");"
    ];
}
