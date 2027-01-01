using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private static readonly string[] ClassCounselorStatements =
    [
        """
        ALTER TABLE "AdministrativeClasses"
            ADD COLUMN "CounselorUserId" TEXT NULL;
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_AdministrativeClasses_CounselorUserId"
            ON "AdministrativeClasses" ("CounselorUserId");
        """
    ];

    private static readonly string[] CourseSelectionStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "CourseSelectionRounds" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_CourseSelectionRounds" PRIMARY KEY,
            "AcademicTermId" TEXT NOT NULL,
            "Name" TEXT NOT NULL,
            "StartsAt" TEXT NOT NULL,
            "EndsAt" TEXT NOT NULL,
            "WithdrawalEndsAt" TEXT NOT NULL,
            "MaxCredits" TEXT NOT NULL,
            "Status" INTEGER NOT NULL,
            "Notes" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_CourseSelectionRounds_AcademicTerms_AcademicTermId"
                FOREIGN KEY ("AcademicTermId") REFERENCES "AcademicTerms" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_CourseSelectionRounds_AcademicTermId_Status"
            ON "CourseSelectionRounds" ("AcademicTermId", "Status");
        """,
        """
        CREATE TABLE IF NOT EXISTS "CourseSelectionOfferings" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_CourseSelectionOfferings" PRIMARY KEY,
            "CourseSelectionRoundId" TEXT NOT NULL,
            "TeachingTaskId" TEXT NOT NULL,
            "Capacity" INTEGER NOT NULL,
            "IsOpenToAll" INTEGER NOT NULL,
            "Notes" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_CourseSelectionOfferings_CourseSelectionRounds_CourseSelectionRoundId"
                FOREIGN KEY ("CourseSelectionRoundId") REFERENCES "CourseSelectionRounds" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_CourseSelectionOfferings_TeachingTasks_TeachingTaskId"
                FOREIGN KEY ("TeachingTaskId") REFERENCES "TeachingTasks" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_CourseSelectionOfferings_CourseSelectionRoundId_TeachingTaskId"
            ON "CourseSelectionOfferings" ("CourseSelectionRoundId", "TeachingTaskId");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_CourseSelectionOfferings_TeachingTaskId"
            ON "CourseSelectionOfferings" ("TeachingTaskId");
        """,
        """
        CREATE TABLE IF NOT EXISTS "CourseEnrollments" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_CourseEnrollments" PRIMARY KEY,
            "CourseSelectionOfferingId" TEXT NOT NULL,
            "StudentId" TEXT NOT NULL,
            "Status" INTEGER NOT NULL,
            "EnrolledAt" TEXT NOT NULL,
            "WithdrawnAt" TEXT NULL,
            "CreatedAt" TEXT NOT NULL,
            "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_CourseEnrollments_CourseSelectionOfferings_CourseSelectionOfferingId"
                FOREIGN KEY ("CourseSelectionOfferingId") REFERENCES "CourseSelectionOfferings" ("Id")
                ON DELETE CASCADE,
            CONSTRAINT "FK_CourseEnrollments_Students_StudentId"
                FOREIGN KEY ("StudentId") REFERENCES "Students" ("Id") ON DELETE RESTRICT
        );
        """,
        """
        CREATE UNIQUE INDEX IF NOT EXISTS "IX_CourseEnrollments_CourseSelectionOfferingId_StudentId"
            ON "CourseEnrollments" ("CourseSelectionOfferingId", "StudentId");
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_CourseEnrollments_StudentId_Status"
            ON "CourseEnrollments" ("StudentId", "Status");
        """
    ];

    private static readonly string[] RetakeEnrollmentStatements =
    [
        """
        ALTER TABLE "CourseEnrollments"
        ADD COLUMN "EnrollmentType" INTEGER NOT NULL DEFAULT 1;
        """
    ];

    private static readonly string[] CourseSelectionWaitlistStatements =
    [
        """
        ALTER TABLE "CourseEnrollments"
        ADD COLUMN "WaitlistedAt" TEXT NULL;
        """,
        """
        CREATE INDEX IF NOT EXISTS "IX_CE_Offering_Status_WaitlistedAt"
        ON "CourseEnrollments" ("CourseSelectionOfferingId", "Status", "WaitlistedAt");
        """
    ];

    private static readonly string[] RetakeOnlyCourseSelectionScopeStatements =
    [
        "ALTER TABLE \"CourseSelectionRounds\" ADD COLUMN \"Scope\" INTEGER NOT NULL DEFAULT 1;"
    ];

    private static readonly string[] CourseEquivalencyRulesAndWaitlistAuditStatements =
    [
        """
        CREATE TABLE "CourseEquivalencyRules" (
            "Id" TEXT NOT NULL CONSTRAINT "PK_CourseEquivalencyRules" PRIMARY KEY,
            "OriginalCourseId" TEXT NOT NULL, "SubstituteCourseId" TEXT NOT NULL,
            "MajorId" TEXT NULL, "EffectiveGrade" INTEGER NULL, "IsEnabled" INTEGER NOT NULL,
            "Notes" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL,
            CONSTRAINT "FK_CourseEquivalencyRules_OriginalCourse" FOREIGN KEY ("OriginalCourseId") REFERENCES "Courses" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_CourseEquivalencyRules_SubstituteCourse" FOREIGN KEY ("SubstituteCourseId") REFERENCES "Courses" ("Id") ON DELETE RESTRICT,
            CONSTRAINT "FK_CourseEquivalencyRules_Major" FOREIGN KEY ("MajorId") REFERENCES "Majors" ("Id") ON DELETE RESTRICT
        );
        CREATE UNIQUE INDEX "IX_CourseEquivalencyRules_Scope" ON "CourseEquivalencyRules" ("OriginalCourseId", "SubstituteCourseId", "MajorId", "EffectiveGrade");
        CREATE INDEX "IX_CourseEquivalencyRules_IsEnabled_OriginalCourseId" ON "CourseEquivalencyRules" ("IsEnabled", "OriginalCourseId");
        """,
        "ALTER TABLE \"CourseSubstitutions\" ADD COLUMN \"CourseEquivalencyRuleId\" TEXT NULL;",
        "ALTER TABLE \"CourseEnrollments\" ADD COLUMN \"WaitlistResolvedAt\" TEXT NULL;",
        "ALTER TABLE \"CourseEnrollments\" ADD COLUMN \"WaitlistResolutionReason\" TEXT NULL;"
    ];
}
