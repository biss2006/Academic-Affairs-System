using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private static readonly string[] ThesisManuscriptAndDefenseStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "ThesisManuscripts" (
            "Id" TEXT NOT NULL PRIMARY KEY,
            "ProjectId" TEXT NOT NULL REFERENCES "GraduationThesisProjects" ("Id") ON DELETE RESTRICT,
            "Version" INTEGER NOT NULL,
            "IsDefenseRevision" INTEGER NOT NULL,
            "StudentNote" TEXT NULL,
            "AdvisorReviewedByUserId" TEXT NULL,
            "AdvisorReviewedAt" datetime(6) NULL,
            "AdvisorApproved" INTEGER NULL,
            "AdvisorNote" TEXT NULL,
            "ReviewerId" TEXT NULL REFERENCES "Teachers" ("Id") ON DELETE RESTRICT,
            "ReviewedByUserId" TEXT NULL,
            "ReviewedAt" datetime(6) NULL,
            "AdmittedToDefense" INTEGER NULL,
            "ReviewerNote" TEXT NULL,
            "CreatedAt" datetime(6) NOT NULL,
            "UpdatedAt" datetime(6) NOT NULL
        );
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_ThesisManuscripts_ProjectId_Version" ON "ThesisManuscripts" ("ProjectId", "Version");""",
        """CREATE INDEX IF NOT EXISTS "IX_ThesisManuscripts_ReviewerId" ON "ThesisManuscripts" ("ReviewerId");""",
        """
        CREATE TABLE IF NOT EXISTS "ThesisDefensePanels" (
            "Id" TEXT NOT NULL PRIMARY KEY,
            "BatchId" TEXT NOT NULL REFERENCES "GraduationThesisBatches" ("Id") ON DELETE RESTRICT,
            "Name" TEXT NOT NULL,
            "StartsAt" datetime(6) NOT NULL,
            "Location" TEXT NOT NULL,
            "ChairId" TEXT NOT NULL REFERENCES "Teachers" ("Id") ON DELETE RESTRICT,
            "Revision" TEXT NOT NULL,
            "CreatedAt" datetime(6) NOT NULL,
            "UpdatedAt" datetime(6) NOT NULL
        );
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_ThesisDefensePanels_BatchId_Name" ON "ThesisDefensePanels" ("BatchId", "Name");""",
        """CREATE INDEX IF NOT EXISTS "IX_ThesisDefensePanels_ChairId" ON "ThesisDefensePanels" ("ChairId");""",
        """
        CREATE TABLE IF NOT EXISTS "ThesisDefensePanelMembers" (
            "PanelId" TEXT NOT NULL REFERENCES "ThesisDefensePanels" ("Id") ON DELETE CASCADE,
            "TeacherId" TEXT NOT NULL REFERENCES "Teachers" ("Id") ON DELETE RESTRICT,
            PRIMARY KEY ("PanelId", "TeacherId")
        );
        """,
        """CREATE INDEX IF NOT EXISTS "IX_ThesisDefensePanelMembers_TeacherId" ON "ThesisDefensePanelMembers" ("TeacherId");""",
        """
        CREATE TABLE IF NOT EXISTS "ThesisDefenseRounds" (
            "Id" TEXT NOT NULL PRIMARY KEY,
            "ProjectId" TEXT NOT NULL REFERENCES "GraduationThesisProjects" ("Id") ON DELETE RESTRICT,
            "PanelId" TEXT NOT NULL REFERENCES "ThesisDefensePanels" ("Id") ON DELETE RESTRICT,
            "ManuscriptId" TEXT NOT NULL REFERENCES "ThesisManuscripts" ("Id") ON DELETE RESTRICT,
            "Round" INTEGER NOT NULL,
            "Decision" INTEGER NULL,
            "Score" TEXT NULL,
            "Note" TEXT NULL,
            "DecidedByUserId" TEXT NULL,
            "DecidedAt" datetime(6) NULL,
            "CreatedAt" datetime(6) NOT NULL,
            "UpdatedAt" datetime(6) NOT NULL
        );
        """,
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_ThesisDefenseRounds_ProjectId_Round" ON "ThesisDefenseRounds" ("ProjectId", "Round");""",
        """CREATE INDEX IF NOT EXISTS "IX_ThesisDefenseRounds_PanelId" ON "ThesisDefenseRounds" ("PanelId");""",
        """CREATE INDEX IF NOT EXISTS "IX_ThesisDefenseRounds_ManuscriptId" ON "ThesisDefenseRounds" ("ManuscriptId");"""
    ];

    private static readonly string[] GraduationThesisStatements =
    [
        """
        CREATE TABLE IF NOT EXISTS "GraduationThesisBatches" (
            "Id" TEXT NOT NULL PRIMARY KEY,
            "Name" TEXT NOT NULL,
            "GraduationYear" INTEGER NOT NULL,
            "AcademicTermId" TEXT NOT NULL REFERENCES "AcademicTerms" ("Id") ON DELETE RESTRICT,
            "CollegeId" TEXT NOT NULL REFERENCES "Colleges" ("Id") ON DELETE RESTRICT,
            "ProposalDeadline" date NOT NULL,
            "IsOpen" INTEGER NOT NULL,
            "Revision" TEXT NOT NULL,
            "CreatedAt" datetime(6) NOT NULL,
            "UpdatedAt" datetime(6) NOT NULL
        );
        """,
        """CREATE INDEX IF NOT EXISTS "IX_GraduationThesisBatches_AcademicTermId" ON "GraduationThesisBatches" ("AcademicTermId");""",
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_GraduationThesisBatches_CollegeId_GraduationYear_AcademicTermId" ON "GraduationThesisBatches" ("CollegeId", "GraduationYear", "AcademicTermId");""",
        """
        CREATE TABLE IF NOT EXISTS "GraduationThesisProjects" (
            "Id" TEXT NOT NULL PRIMARY KEY,
            "BatchId" TEXT NOT NULL REFERENCES "GraduationThesisBatches" ("Id") ON DELETE RESTRICT,
            "GraduationYear" INTEGER NOT NULL,
            "StudentId" TEXT NOT NULL REFERENCES "Students" ("Id") ON DELETE RESTRICT,
            "Title" TEXT NULL,
            "AdvisorId" TEXT NULL REFERENCES "Teachers" ("Id") ON DELETE RESTRICT,
            "ProposalStatus" INTEGER NOT NULL,
            "Revision" TEXT NOT NULL,
            "CreatedAt" datetime(6) NOT NULL,
            "UpdatedAt" datetime(6) NOT NULL
        );
        """,
        """CREATE INDEX IF NOT EXISTS "IX_GraduationThesisProjects_AdvisorId" ON "GraduationThesisProjects" ("AdvisorId");""",
        """CREATE INDEX IF NOT EXISTS "IX_GraduationThesisProjects_BatchId" ON "GraduationThesisProjects" ("BatchId");""",
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_GraduationThesisProjects_StudentId_GraduationYear" ON "GraduationThesisProjects" ("StudentId", "GraduationYear");""",
        """
        CREATE TABLE IF NOT EXISTS "ThesisProposalSubmissions" (
            "Id" TEXT NOT NULL PRIMARY KEY,
            "ProjectId" TEXT NOT NULL REFERENCES "GraduationThesisProjects" ("Id") ON DELETE RESTRICT,
            "Version" INTEGER NOT NULL,
            "Title" TEXT NOT NULL,
            "AdvisorId" TEXT NOT NULL REFERENCES "Teachers" ("Id") ON DELETE RESTRICT,
            "Note" TEXT NULL,
            "Status" INTEGER NOT NULL,
            "ReviewedByUserId" TEXT NULL,
            "ReviewedAt" datetime(6) NULL,
            "ReviewNote" TEXT NULL,
            "CreatedAt" datetime(6) NOT NULL,
            "UpdatedAt" datetime(6) NOT NULL
        );
        """,
        """CREATE INDEX IF NOT EXISTS "IX_ThesisProposalSubmissions_AdvisorId" ON "ThesisProposalSubmissions" ("AdvisorId");""",
        """CREATE UNIQUE INDEX IF NOT EXISTS "IX_ThesisProposalSubmissions_ProjectId_Version" ON "ThesisProposalSubmissions" ("ProjectId", "Version");""",
        """
        CREATE TABLE IF NOT EXISTS "ThesisAssignmentChanges" (
            "Id" TEXT NOT NULL PRIMARY KEY,
            "ProjectId" TEXT NOT NULL REFERENCES "GraduationThesisProjects" ("Id") ON DELETE CASCADE,
            "PreviousTitle" TEXT NULL,
            "PreviousAdvisorId" TEXT NULL,
            "Title" TEXT NOT NULL,
            "AdvisorId" TEXT NOT NULL,
            "ChangedByUserId" TEXT NOT NULL,
            "Reason" TEXT NULL,
            "CreatedAt" datetime(6) NOT NULL,
            "UpdatedAt" datetime(6) NOT NULL
        );
        """,
        """CREATE INDEX IF NOT EXISTS "IX_ThesisAssignmentChanges_ProjectId" ON "ThesisAssignmentChanges" ("ProjectId");"""
    ];
}
