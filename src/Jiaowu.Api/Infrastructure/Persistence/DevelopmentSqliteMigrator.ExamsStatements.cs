using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private static readonly string[] ExamsStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "ExamPlans" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ExamPlans" PRIMARY KEY,
            "AcademicTermId" TEXT NOT NULL, "Name" TEXT NOT NULL,
            "Status" INTEGER NOT NULL, "Notes" TEXT NULL, "PublishedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_ExamPlans_AcademicTerms_AcademicTermId"
              FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id") ON DELETE RESTRICT
        );
        """,
        """CREATE INDEX IF NOT EXISTS "IX_ExamPlans_AcademicTermId_Status" ON "ExamPlans" ("AcademicTermId", "Status");""",
        """
        CREATE TABLE IF NOT EXISTS "ExamSessions" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ExamSessions" PRIMARY KEY,
            "ExamPlanId" TEXT NOT NULL, "TeachingTaskId" TEXT NOT NULL,
            "ClassroomId" TEXT NOT NULL, "StartsAt" TEXT NOT NULL, "EndsAt" TEXT NOT NULL,
            "Notes" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_ExamSessions_ExamPlans_ExamPlanId" FOREIGN KEY ("ExamPlanId")
              REFERENCES "ExamPlans" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_ExamSessions_TeachingTasks_TeachingTaskId" FOREIGN KEY ("TeachingTaskId")
              REFERENCES "TeachingTasks" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_ExamSessions_Classrooms_ClassroomId" FOREIGN KEY ("ClassroomId")
              REFERENCES "Classrooms" ("Id") ON DELETE RESTRICT
        );
        """,
        """CREATE INDEX IF NOT EXISTS "IX_ExamSessions_ExamPlanId_StartsAt" ON "ExamSessions" ("ExamPlanId", "StartsAt");""",
        """CREATE INDEX IF NOT EXISTS "IX_ExamSessions_TeachingTaskId" ON "ExamSessions" ("TeachingTaskId");""",
        """CREATE INDEX IF NOT EXISTS "IX_ExamSessions_ClassroomId" ON "ExamSessions" ("ClassroomId");""",
        """
        CREATE TABLE IF NOT EXISTS "ExamSessionInvigilators" (
            "ExamSessionId" TEXT NOT NULL, "TeacherId" TEXT NOT NULL,
            CONSTRAINT "PK_ExamSessionInvigilators" PRIMARY KEY ("ExamSessionId", "TeacherId"),
            CONSTRAINT "FK_ExamSessionInvigilators_ExamSessions_ExamSessionId"
              FOREIGN KEY ("ExamSessionId") REFERENCES "ExamSessions" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_ExamSessionInvigilators_Teachers_TeacherId"
              FOREIGN KEY ("TeacherId") REFERENCES "Teachers" ("Id") ON DELETE RESTRICT
        );
        """,
        """CREATE INDEX IF NOT EXISTS "IX_ExamSessionInvigilators_TeacherId" ON "ExamSessionInvigilators" ("TeacherId");"""
    ];

    private static readonly string[] ExamSchedulingOptimizationStatements =
    [
        """
        ALTER TABLE "ExamSessions" ADD COLUMN "ExamDate" TEXT NOT NULL DEFAULT '2027-01-01';
        """,
        """
        ALTER TABLE "ExamSessions" ADD COLUMN "StartPeriod" INTEGER NOT NULL DEFAULT 1;
        """,
        """
        ALTER TABLE "ExamSessions" ADD COLUMN "PeriodCount" INTEGER NOT NULL DEFAULT 2;
        """,
        """
        ALTER TABLE "ExamSessions" ADD COLUMN "RequiredBuildingId" TEXT NULL;
        """,
        """
        ALTER TABLE "ExamSessions" ADD COLUMN "RequiredBuildingIds" TEXT NULL;
        """,
        """
        ALTER TABLE "ExamSessions" ADD COLUMN "RequiredInvigilatorCount" INTEGER NOT NULL DEFAULT 2;
        """,
        """
        CREATE TABLE "ExamSessions_Temp" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ExamSessions" PRIMARY KEY,
            "ExamPlanId" TEXT NOT NULL,
            "TeachingTaskId" TEXT NOT NULL,
            "ClassroomId" TEXT NULL,
            "ExamDate" TEXT NOT NULL,
            "StartPeriod" INTEGER NOT NULL,
            "PeriodCount" INTEGER NOT NULL,
            "StartsAt" TEXT NOT NULL,
            "EndsAt" TEXT NOT NULL,
            "RequiredBuildingId" TEXT NULL,
            "RequiredBuildingIds" TEXT NULL,
            "RequiredInvigilatorCount" INTEGER NOT NULL,
            "Notes" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_ExamSessions_ExamPlans_ExamPlanId"
                FOREIGN KEY ("ExamPlanId") REFERENCES "ExamPlans" ("Id") ON DELETE CASCADE,
            CONSTRAINT "FK_ExamSessions_TeachingTasks_TeachingTaskId"
                FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_ExamSessions_Classrooms_ClassroomId"
                FOREIGN KEY ("ClassroomId") REFERENCES "Classrooms" ("Id") ON DELETE SET NULL,
            CONSTRAINT "FK_ExamSessions_Buildings_RequiredBuildingId"
                FOREIGN KEY ("RequiredBuildingId") REFERENCES "Buildings" ("Id") ON DELETE SET NULL
        );
        """,
        """
        INSERT INTO "ExamSessions_Temp"
            ("Id","ExamPlanId","TeachingTaskId","ClassroomId","ExamDate",
             "StartPeriod","PeriodCount","StartsAt","EndsAt",
             "RequiredBuildingId","RequiredInvigilatorCount",
             "Notes","CreatedAt","UpdatedAt")
        SELECT "Id","ExamPlanId","TeachingTaskId","ClassroomId",
               '2027-01-01',
               1,2,
               "StartsAt","EndsAt",
               NULL,2,
               "Notes","CreatedAt","UpdatedAt"
        FROM "ExamSessions";
        """,
        "DROP TABLE \"ExamSessions\";",
        "ALTER TABLE \"ExamSessions_Temp\" RENAME TO \"ExamSessions\";",
        """
        CREATE INDEX "IX_ExamSessions_ExamPlanId_StartsAt"
            ON "ExamSessions" ("ExamPlanId", "StartsAt");
        """,
        """
        CREATE INDEX "IX_ExamSessions_TeachingTaskId"
            ON "ExamSessions" ("TeachingTaskId");
        """,
        """
        CREATE INDEX "IX_ExamSessions_ExamPlanId_ExamDate"
            ON "ExamSessions" ("ExamPlanId", "ExamDate");
        """,
        """
        CREATE INDEX "IX_ExamSessions_RequiredBuildingId"
            ON "ExamSessions" ("RequiredBuildingId");
        """
    ];

    private static readonly string[] OtherExamResultsStatements =
    [
        """ALTER TABLE "OtherExamBatches" ADD COLUMN "ExamCode" TEXT NULL;""",
        """CREATE TABLE IF NOT EXISTS "OtherExamBatches" ("Id" TEXT NOT NULL CONSTRAINT "PK_OtherExamBatches" PRIMARY KEY, "ExamCode" TEXT NULL, "Name" TEXT NOT NULL, "Organizer" TEXT NULL, "ExamDate" TEXT NOT NULL, "MetricKind" INTEGER NOT NULL, "MaxScore" TEXT NULL, "LevelOptions" TEXT NULL, "Status" INTEGER NOT NULL, "PublicationCount" INTEGER NOT NULL, "PublishedAt" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL);""",
        """CREATE INDEX IF NOT EXISTS "IX_OtherExamBatches_Status_ExamDate" ON "OtherExamBatches" ("Status", "ExamDate");""",
        """CREATE TABLE IF NOT EXISTS "OtherExamResults" ("Id" TEXT NOT NULL CONSTRAINT "PK_OtherExamResults" PRIMARY KEY, "OtherExamBatchId" TEXT NOT NULL, "StudentId" TEXT NOT NULL, "AttemptNumber" INTEGER NOT NULL, "Score" TEXT NULL, "Level" TEXT NULL, "IsPassed" INTEGER NULL, "Notes" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "FK_OtherExamResults_OtherExamBatches" FOREIGN KEY ("OtherExamBatchId") REFERENCES "OtherExamBatches" ("Id") ON DELETE CASCADE, CONSTRAINT "FK_OtherExamResults_Students" FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT);""",
        """DROP INDEX IF EXISTS "IX_OtherExamResults_OtherExamBatchId_StudentId_AttemptNumber";""",
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_OtherExamResults_OtherExamBatchId_StudentId" ON "OtherExamResults" ("OtherExamBatchId", "StudentId");""",
        """CREATE INDEX IF NOT EXISTS "IX_OtherExamResults_StudentId_OtherExamBatchId" ON "OtherExamResults" ("StudentId", "OtherExamBatchId");"""
    ];

    private const string MakeupExamsMigration = "MakeupExams";

    private static readonly string[] MakeupExamStatements =
    [
        """CREATE TABLE "MakeupExamPlans" ("Id" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, "AcademicTermId" TEXT NOT NULL, "Name" TEXT NOT NULL, "Status" INTEGER NOT NULL, "Notes" TEXT NULL, "PublishedAt" TEXT NULL, CONSTRAINT "PK_MakeupExamPlans" PRIMARY KEY ("Id"), CONSTRAINT "FK_MakeupExamPlans_AcademicTerms_AcademicTermId" FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id") ON DELETE RESTRICT);""",
        """CREATE INDEX "IX_MakeupExamPlans_AcademicTermId_Status" ON "MakeupExamPlans" ("AcademicTermId", "Status");""",
        """CREATE TABLE "MakeupExamSessions" ("Id" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, "MakeupExamPlanId" TEXT NOT NULL, "TeachingTaskId" TEXT NOT NULL, "ClassroomId" TEXT NULL, "ExamDate" TEXT NOT NULL, "StartPeriod" INTEGER NOT NULL, "PeriodCount" INTEGER NOT NULL, "StartsAt" TEXT NOT NULL, "EndsAt" TEXT NOT NULL, "RequiredBuildingId" TEXT NULL, "RequiredBuildingIds" TEXT NULL, "RequiredInvigilatorCount" INTEGER NOT NULL, "Notes" TEXT NULL, CONSTRAINT "PK_MakeupExamSessions" PRIMARY KEY ("Id"), CONSTRAINT "FK_MakeupExamSessions_MakeupExamPlans_MakeupExamPlanId" FOREIGN KEY ("MakeupExamPlanId") REFERENCES "MakeupExamPlans" ("Id") ON DELETE CASCADE, CONSTRAINT "FK_MakeupExamSessions_TeachingTasks_TeachingTaskId" FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE RESTRICT, CONSTRAINT "FK_MakeupExamSessions_Classrooms_ClassroomId" FOREIGN KEY ("ClassroomId") REFERENCES "Classrooms" ("Id") ON DELETE SET NULL, CONSTRAINT "FK_MakeupExamSessions_Buildings_RequiredBuildingId" FOREIGN KEY ("RequiredBuildingId") REFERENCES "Buildings" ("Id") ON DELETE SET NULL);""",
        """CREATE INDEX "IX_MakeupExamSessions_MakeupExamPlanId_StartsAt" ON "MakeupExamSessions" ("MakeupExamPlanId", "StartsAt");""",
        """CREATE INDEX "IX_MakeupExamSessions_TeachingTaskId" ON "MakeupExamSessions" ("TeachingTaskId");""",
        """CREATE INDEX "IX_MakeupExamSessions_MakeupExamPlanId_ExamDate" ON "MakeupExamSessions" ("MakeupExamPlanId", "ExamDate");""",
        """CREATE INDEX "IX_MakeupExamSessions_RequiredBuildingId" ON "MakeupExamSessions" ("RequiredBuildingId");""",
        """CREATE TABLE "MakeupExamSessionInvigilators" ("MakeupExamSessionId" TEXT NOT NULL, "TeacherId" TEXT NOT NULL, CONSTRAINT "PK_MakeupExamSessionInvigilators" PRIMARY KEY ("MakeupExamSessionId", "TeacherId"), CONSTRAINT "FK_MakeupExamSessionInvigilators_MakeupExamSessions_MakeupExamSessionId" FOREIGN KEY ("MakeupExamSessionId") REFERENCES "MakeupExamSessions" ("Id") ON DELETE CASCADE, CONSTRAINT "FK_MakeupExamSessionInvigilators_Teachers_TeacherId" FOREIGN KEY ("TeacherId") REFERENCES "Teachers" ("Id") ON DELETE RESTRICT);""",
        """CREATE TABLE "MakeupExamEnrollments" ("MakeupExamSessionId" TEXT NOT NULL, "StudentId" TEXT NOT NULL, "Reason" INTEGER NOT NULL, "SourceGradeRecordId" TEXT NULL, "SourceDeferredExamId" TEXT NULL, "MakeupScore" TEXT NULL, CONSTRAINT "PK_MakeupExamEnrollments" PRIMARY KEY ("MakeupExamSessionId", "StudentId"), CONSTRAINT "FK_MakeupExamEnrollments_MakeupExamSessions_MakeupExamSessionId" FOREIGN KEY ("MakeupExamSessionId") REFERENCES "MakeupExamSessions" ("Id") ON DELETE CASCADE, CONSTRAINT "FK_MakeupExamEnrollments_Students_StudentId" FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT, CONSTRAINT "FK_MakeupExamEnrollments_GradeRecords_SourceGradeRecordId" FOREIGN KEY ("SourceGradeRecordId") REFERENCES "GradeRecords" ("Id") ON DELETE SET NULL, CONSTRAINT "FK_MakeupExamEnrollments_DeferredExams_SourceDeferredExamId" FOREIGN KEY ("SourceDeferredExamId") REFERENCES "DeferredExams" ("Id") ON DELETE SET NULL);""",
        """CREATE INDEX "IX_MakeupExamEnrollments_StudentId_MakeupExamSessionId" ON "MakeupExamEnrollments" ("StudentId", "MakeupExamSessionId");""",
    ];

    private const string MakeupExamAutoJobsMigration = "MakeupExamAutoJobs";

    private static readonly string[] MakeupExamAutoJobStatements =
    [
        """CREATE TABLE "MakeupExamAutoJobs" ("Id" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, "MakeupExamPlanId" TEXT NOT NULL, "Status" INTEGER NOT NULL, "TotalCourses" INTEGER NOT NULL, "ProcessedCourses" INTEGER NOT NULL, "CreatedSessions" INTEGER NOT NULL, "EnrolledStudents" INTEGER NOT NULL, "MessagesJson" TEXT NULL, "ErrorMessage" TEXT NULL, "StartedAt" TEXT NULL, "CompletedAt" TEXT NULL, CONSTRAINT "PK_MakeupExamAutoJobs" PRIMARY KEY ("Id"), CONSTRAINT "FK_MakeupExamAutoJobs_MakeupExamPlans_MakeupExamPlanId" FOREIGN KEY ("MakeupExamPlanId") REFERENCES "MakeupExamPlans" ("Id") ON DELETE CASCADE);""",
        """CREATE INDEX "IX_MakeupExamAutoJobs_MakeupExamPlanId_CreatedAt" ON "MakeupExamAutoJobs" ("MakeupExamPlanId", "CreatedAt");""",
        """CREATE INDEX "IX_MakeupExamAutoJobs_Status_CreatedAt" ON "MakeupExamAutoJobs" ("Status", "CreatedAt");""",
    ];

    private const string ExamArrangementJobsMigration = "ExamArrangementJobs";

    private static readonly string[] ExamArrangementJobStatements =
    [
        """CREATE TABLE "ExamArrangementJobs" ("Id" TEXT NOT NULL, "Kind" INTEGER NOT NULL, "PlanId" TEXT NOT NULL, "ActivePlanId" TEXT NULL, "RequestedByUserId" TEXT NULL, "SessionIdsJson" TEXT NULL, "AssignClassrooms" INTEGER NOT NULL, "AssignInvigilators" INTEGER NOT NULL, "Status" INTEGER NOT NULL, "TotalSessions" INTEGER NOT NULL, "ProcessedSessions" INTEGER NOT NULL, "CurrentStep" TEXT NULL, "ResultMessage" TEXT NULL, "ErrorMessage" TEXT NULL, "StartedAt" TEXT NULL, "CompletedAt" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "PK_ExamArrangementJobs" PRIMARY KEY ("Id"));""",
        """CREATE INDEX "IX_ExamArrangementJobs_Kind_Plan_CreatedAt" ON "ExamArrangementJobs" ("Kind", "PlanId", "CreatedAt");""",
        """CREATE INDEX "IX_ExamArrangementJobs_RequestedByUserId" ON "ExamArrangementJobs" ("RequestedByUserId");""",
        """CREATE INDEX "IX_ExamArrangementJobs_Status_CreatedAt" ON "ExamArrangementJobs" ("Status", "CreatedAt");""",
        """CREATE UNIQUE INDEX "UX_ExamArrangementJobs_Kind_ActivePlan" ON "ExamArrangementJobs" ("Kind", "ActivePlanId");""",
    ];

    private const string ExamSignInExportJobsMigration = "ExamSignInExportJobs";

    private static readonly string[] ExamSignInExportJobStatements =
    [
        """CREATE TABLE "ExamSignInExportJobs" ("Id" TEXT NOT NULL, "PlanId" TEXT NOT NULL, "Status" INTEGER NOT NULL, "RequestedByUserId" TEXT NULL, "FileName" TEXT NULL, "FileBytes" BLOB NULL, "FileSize" INTEGER NOT NULL, "CurrentStep" TEXT NULL, "ErrorMessage" TEXT NULL, "StartedAt" TEXT NULL, "CompletedAt" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, CONSTRAINT "PK_ExamSignInExportJobs" PRIMARY KEY ("Id"));""",
        """CREATE INDEX "IX_ExamSignInExportJobs_PlanId_CreatedAt" ON "ExamSignInExportJobs" ("PlanId", "CreatedAt");""",
        """CREATE INDEX "IX_ExamSignInExportJobs_Status_CreatedAt" ON "ExamSignInExportJobs" ("Status", "CreatedAt");""",
        """CREATE INDEX "IX_ExamSignInExportJobs_RequestedByUserId" ON "ExamSignInExportJobs" ("RequestedByUserId");""",
    ];

    private static readonly string[] ExamRoomMixingStatements =
    [
        """
        CREATE TABLE "ExamRooms" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ExamRooms" PRIMARY KEY,
            "ExamPlanId" TEXT NOT NULL,
            "CourseId" TEXT NOT NULL,
            "ClassroomId" TEXT NOT NULL,
            "ExamDate" TEXT NOT NULL,
            "StartPeriod" INTEGER NOT NULL,
            "PeriodCount" INTEGER NOT NULL,
            "StartsAt" TEXT NOT NULL,
            "EndsAt" TEXT NOT NULL,
            "RequiredInvigilatorCount" INTEGER NOT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_ExamRooms_ExamPlans_ExamPlanId"
                FOREIGN KEY ("ExamPlanId") REFERENCES "ExamPlans" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_ExamRooms_Courses_CourseId"
                FOREIGN KEY ("CourseId") REFERENCES "Courses" ("Id")
                ON DELETE RESTRICT,
            CONSTRAINT "FK_ExamRooms_Classrooms_ClassroomId"
                FOREIGN KEY ("ClassroomId") REFERENCES "Classrooms" ("Id")
                ON DELETE RESTRICT
        );
        """,
        """
        CREATE INDEX "IX_ExamRooms_Plan_Time"
        ON "ExamRooms" ("ExamPlanId", "StartsAt");
        """,
        """
        CREATE INDEX "IX_ExamRooms_Plan_Room_Time"
        ON "ExamRooms" ("ExamPlanId", "ClassroomId", "StartsAt");
        """,
        """
        CREATE INDEX "IX_ExamRooms_CourseId"
        ON "ExamRooms" ("CourseId");
        """,
        """
        CREATE INDEX "IX_ExamRooms_ClassroomId"
        ON "ExamRooms" ("ClassroomId");
        """,
        """
        CREATE TABLE "ExamRoomSessions" (
            "ExamRoomId" TEXT NOT NULL,
            "ExamSessionId" TEXT NOT NULL,
            CONSTRAINT "PK_ExamRoomSessions"
                PRIMARY KEY ("ExamRoomId", "ExamSessionId"),
            CONSTRAINT "FK_ExamRoomSessions_ExamRooms_ExamRoomId"
                FOREIGN KEY ("ExamRoomId") REFERENCES "ExamRooms" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_ExamRoomSessions_ExamSessions_ExamSessionId"
                FOREIGN KEY ("ExamSessionId") REFERENCES "ExamSessions" ("Id")
                ON DELETE RESTRICT
        );
        """,
        """
        CREATE INDEX "IX_ExamRoomSessions_SessionId"
        ON "ExamRoomSessions" ("ExamSessionId");
        """,
        """
        CREATE TABLE "ExamSeats" (
            "ExamRoomId" TEXT NOT NULL,
            "ExamSessionId" TEXT NOT NULL,
            "StudentId" TEXT NOT NULL,
            "SeatNumber" INTEGER NOT NULL,
            CONSTRAINT "PK_ExamSeats"
                PRIMARY KEY ("ExamRoomId", "StudentId"),
            CONSTRAINT "FK_ExamSeats_ExamRooms_ExamRoomId"
                FOREIGN KEY ("ExamRoomId") REFERENCES "ExamRooms" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_ExamSeats_ExamSessions_ExamSessionId"
                FOREIGN KEY ("ExamSessionId") REFERENCES "ExamSessions" ("Id")
                ON DELETE RESTRICT,
            CONSTRAINT "FK_ExamSeats_Students_StudentId"
                FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id")
                ON DELETE RESTRICT
        );
        """,
        """
        CREATE UNIQUE INDEX "UX_ExamSeats_Session_Student"
        ON "ExamSeats" ("ExamSessionId", "StudentId");
        """,
        """
        CREATE INDEX "IX_ExamSeats_StudentId"
        ON "ExamSeats" ("StudentId");
        """,
        """
        CREATE TABLE "ExamRoomInvigilators" (
            "ExamRoomId" TEXT NOT NULL,
            "TeacherId" TEXT NOT NULL,
            CONSTRAINT "PK_ExamRoomInvigilators"
                PRIMARY KEY ("ExamRoomId", "TeacherId"),
            CONSTRAINT "FK_ExamRoomInvigilators_ExamRooms_ExamRoomId"
                FOREIGN KEY ("ExamRoomId") REFERENCES "ExamRooms" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_ExamRoomInvigilators_Teachers_TeacherId"
                FOREIGN KEY ("TeacherId") REFERENCES "Teachers" ("Id")
                ON DELETE RESTRICT
        );
        """,
        """
        CREATE INDEX "IX_ExamRoomInvigilators_TeacherId"
        ON "ExamRoomInvigilators" ("TeacherId");
        """
    ];

    private static readonly string[] ExamPublishJobStatements =
    [
        """
        CREATE TABLE "ExamPublishJobs" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_ExamPublishJobs" PRIMARY KEY,
            "Kind" INTEGER NOT NULL,
            "PlanId" TEXT NOT NULL,
            "ActivePlanId" TEXT NULL,
            "RequestedByUserId" TEXT NULL,
            "Status" INTEGER NOT NULL,
            "CurrentStep" TEXT NULL,
            "ErrorMessage" TEXT NULL,
            "StartedAt" TEXT NULL,
            "CompletedAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL
        );
        """
    ];
}
