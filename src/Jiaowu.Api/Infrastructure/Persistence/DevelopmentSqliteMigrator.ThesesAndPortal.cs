using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private async Task UpgradeThesesAndPortalAsync(CancellationToken cancellationToken)
    {
        var selectionColumns = await db.Database.SqlQueryRaw<string>(
            """SELECT name AS "Value" FROM pragma_table_info('GraduationThesisBatches')""").ToListAsync(cancellationToken);
        var selectionStatements = new List<string>();
        if (!selectionColumns.Contains("SelectionEnabled")) selectionStatements.Add("ALTER TABLE GraduationThesisBatches ADD COLUMN SelectionEnabled INTEGER NOT NULL DEFAULT 0;");
        if (!selectionColumns.Contains("SelectionDeadline")) selectionStatements.Add("ALTER TABLE GraduationThesisBatches ADD COLUMN SelectionDeadline date NULL;");
        selectionStatements.AddRange([
            """
            CREATE TABLE IF NOT EXISTS "ThesisTopics" (
                "Id" TEXT NOT NULL PRIMARY KEY,
                "BatchId" TEXT NOT NULL REFERENCES "GraduationThesisBatches" ("Id") ON DELETE RESTRICT,
                "AdvisorId" TEXT NOT NULL REFERENCES "Teachers" ("Id") ON DELETE RESTRICT,
                "Title" TEXT NOT NULL, "Requirements" TEXT NOT NULL, "Capacity" INTEGER NOT NULL,
                "Status" INTEGER NOT NULL, "ReviewNote" TEXT NULL, "Revision" TEXT NOT NULL,
                "CreatedAt" datetime(6) NOT NULL, "UpdatedAt" datetime(6) NOT NULL
            );
            """,
            """CREATE INDEX IF NOT EXISTS "IX_ThesisTopics_BatchId_Status" ON "ThesisTopics" ("BatchId", "Status");""",
            """CREATE INDEX IF NOT EXISTS "IX_ThesisTopics_AdvisorId" ON "ThesisTopics" ("AdvisorId");""",
            """
            CREATE TABLE IF NOT EXISTS "ThesisSelectionApplications" (
                "Id" TEXT NOT NULL PRIMARY KEY,
                "ProjectId" TEXT NOT NULL REFERENCES "GraduationThesisProjects" ("Id") ON DELETE RESTRICT,
                "TopicId" TEXT NULL REFERENCES "ThesisTopics" ("Id") ON DELETE RESTRICT,
                "AdvisorId" TEXT NOT NULL REFERENCES "Teachers" ("Id") ON DELETE RESTRICT,
                "Title" TEXT NOT NULL, "Statement" TEXT NOT NULL, "Status" INTEGER NOT NULL,
                "AdvisorNote" TEXT NULL, "CollegeNote" TEXT NULL, "Revision" TEXT NOT NULL,
                "CreatedAt" datetime(6) NOT NULL, "UpdatedAt" datetime(6) NOT NULL
            );
            """,
            """CREATE INDEX IF NOT EXISTS "IX_ThesisSelectionApplications_ProjectId_Status" ON "ThesisSelectionApplications" ("ProjectId", "Status");""",
            """CREATE INDEX IF NOT EXISTS "IX_ThesisSelectionApplications_TopicId_Status" ON "ThesisSelectionApplications" ("TopicId", "Status");""",
            """CREATE INDEX IF NOT EXISTS "IX_ThesisSelectionApplications_AdvisorId" ON "ThesisSelectionApplications" ("AdvisorId");"""
        ]);
        await ApplyMigrationAsync("20261211_thesis_selection", selectionStatements, cancellationToken);
        var processProjectColumns = await db.Database.SqlQueryRaw<string>(
            """SELECT name AS "Value" FROM pragma_table_info('GraduationThesisProjects')""").ToListAsync(cancellationToken);
        var processStatements = new List<string>();
        if (!selectionColumns.Contains("ProcessManagementEnabled")) processStatements.Add("ALTER TABLE GraduationThesisBatches ADD COLUMN ProcessManagementEnabled INTEGER NOT NULL DEFAULT 0;");
        if (!processProjectColumns.Contains("ProposalDeadlineOverride")) processStatements.Add("ALTER TABLE GraduationThesisProjects ADD COLUMN ProposalDeadlineOverride date NULL;");
        if (!processProjectColumns.Contains("ManuscriptDeadlineOverride")) processStatements.Add("ALTER TABLE GraduationThesisProjects ADD COLUMN ManuscriptDeadlineOverride date NULL;");
        processStatements.AddRange([
            """
            CREATE TABLE IF NOT EXISTS "ThesisProcessRecords" (
                "Id" TEXT NOT NULL PRIMARY KEY,
                "ProjectId" TEXT NOT NULL REFERENCES "GraduationThesisProjects" ("Id") ON DELETE RESTRICT,
                "Kind" INTEGER NOT NULL, "Status" INTEGER NOT NULL, "IsSuperseded" INTEGER NOT NULL,
                "Content" TEXT NOT NULL, "AssignmentTitle" TEXT NOT NULL, "AssignmentAdvisorId" TEXT NOT NULL,
                "CreatedByUserId" TEXT NOT NULL, "ProposedTitle" TEXT NULL, "ProposedAdvisorId" TEXT NULL,
                "ExtendProposal" INTEGER NOT NULL, "RequestedDeadline" date NULL,
                "AdvisorNote" TEXT NULL, "AdvisorReviewedByUserId" TEXT NULL, "AdvisorReviewedAt" datetime(6) NULL,
                "CollegeNote" TEXT NULL, "CollegeReviewedByUserId" TEXT NULL, "CollegeReviewedAt" datetime(6) NULL,
                "Revision" TEXT NOT NULL, "CreatedAt" datetime(6) NOT NULL, "UpdatedAt" datetime(6) NOT NULL
            );
            """,
            """CREATE INDEX IF NOT EXISTS "IX_ThesisProcessRecords_ProjectId_Kind_CreatedAt" ON "ThesisProcessRecords" ("ProjectId", "Kind", "CreatedAt");"""
        ]);
        await ApplyMigrationAsync("20261211_thesis_process", processStatements, cancellationToken);
        var qualityDefinitions = new (string Table, string Name, string Definition)[] {
            ("GraduationThesisBatches", "QualityManagementEnabled", "INTEGER NOT NULL DEFAULT 0"),
            ("GraduationThesisBatches", "AdvisorWeight", "INTEGER NOT NULL DEFAULT 0"),
            ("GraduationThesisBatches", "ReviewerWeight", "INTEGER NOT NULL DEFAULT 0"),
            ("GraduationThesisBatches", "DefenseWeight", "INTEGER NOT NULL DEFAULT 0"),
            ("GraduationThesisProjects", "EligibleManuscriptId", "TEXT NULL"),
            ("GraduationThesisProjects", "EligibilityNote", "TEXT NULL"),
            ("GraduationThesisProjects", "EligibilityReviewedByUserId", "TEXT NULL"),
            ("GraduationThesisProjects", "EligibilityReviewedAt", "datetime(6) NULL"),
            ("ThesisManuscripts", "AdvisorScore", "TEXT NULL"), ("ThesisManuscripts", "ReviewerScore", "TEXT NULL"),
            ("ThesisDefenseRounds", "AdvisorScore", "TEXT NULL"), ("ThesisDefenseRounds", "ReviewerScore", "TEXT NULL"),
            ("ThesisDefenseRounds", "DefenseScore", "TEXT NULL"),
            ("ThesisDefenseRounds", "AdvisorWeight", "INTEGER NOT NULL DEFAULT 0"),
            ("ThesisDefenseRounds", "ReviewerWeight", "INTEGER NOT NULL DEFAULT 0"),
            ("ThesisDefenseRounds", "DefenseWeight", "INTEGER NOT NULL DEFAULT 0"),
            ("ThesisFinalSubmissions", "AdvisorApproved", "INTEGER NULL"), ("ThesisFinalSubmissions", "AdvisorNote", "TEXT NULL"),
            ("ThesisFinalSubmissions", "AdvisorReviewedByUserId", "TEXT NULL"), ("ThesisFinalSubmissions", "AdvisorReviewedAt", "datetime(6) NULL")
        };
        // Run after the existing manuscript and archive tables have been created below.

        var thesisBatchColumns = await db.Database.SqlQueryRaw<string>(
            """SELECT name AS "Value" FROM pragma_table_info('GraduationThesisBatches')""").ToListAsync(cancellationToken);
        var thesisProjectColumns = await db.Database.SqlQueryRaw<string>(
            """SELECT name AS "Value" FROM pragma_table_info('GraduationThesisProjects')""").ToListAsync(cancellationToken);
        var thesisColumns = new List<string>();
        if (!thesisBatchColumns.Contains("ManuscriptDeadline"))
            thesisColumns.Add("ALTER TABLE GraduationThesisBatches ADD COLUMN ManuscriptDeadline date NULL;");
        if (!thesisProjectColumns.Contains("Progress"))
            thesisColumns.Add("ALTER TABLE GraduationThesisProjects ADD COLUMN Progress INTEGER NOT NULL DEFAULT 0;");
        if (!thesisProjectColumns.Contains("ResultPublishedAt"))
            thesisColumns.Add("ALTER TABLE GraduationThesisProjects ADD COLUMN ResultPublishedAt datetime(6) NULL;");
        if (!thesisProjectColumns.Contains("ResultPublishedByUserId"))
            thesisColumns.Add("ALTER TABLE GraduationThesisProjects ADD COLUMN ResultPublishedByUserId TEXT NULL;");
        await ApplyMigrationAsync("20261210_thesis_manuscript_and_defense",
            thesisColumns.Concat(ThesisManuscriptAndDefenseStatements), cancellationToken);
        await ApplyMigrationAsync("20261210_thesis_final_archive",
        [
            """
            CREATE TABLE IF NOT EXISTS "ThesisFinalSubmissions" (
                "Id" TEXT NOT NULL PRIMARY KEY,
                "ProjectId" TEXT NOT NULL REFERENCES "GraduationThesisProjects" ("Id") ON DELETE RESTRICT,
                "Version" INTEGER NOT NULL,
                "StudentNote" TEXT NULL,
                "Status" INTEGER NOT NULL,
                "ReviewedByUserId" TEXT NULL,
                "ReviewedAt" datetime(6) NULL,
                "ReviewNote" TEXT NULL,
                "CreatedAt" datetime(6) NOT NULL,
                "UpdatedAt" datetime(6) NOT NULL
            );
            """,
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_ThesisFinalSubmissions_ProjectId_Version" ON "ThesisFinalSubmissions" ("ProjectId", "Version");"""
        ], cancellationToken);
        var qualityStatements = new List<string>();
        foreach (var table in qualityDefinitions.GroupBy(x => x.Table))
        {
            var existingColumns = await db.Database.SqlQuery<string>(
                $"SELECT name AS \"Value\" FROM pragma_table_info({table.Key})").ToListAsync(cancellationToken);
            qualityStatements.AddRange(table.Where(x => !existingColumns.Contains(x.Name))
                .Select(x => $"ALTER TABLE {x.Table} ADD COLUMN {x.Name} {x.Definition};"));
        }
        await ApplyMigrationAsync("20261211_thesis_quality", qualityStatements, cancellationToken);
        await ApplyMigrationAsync("20261212_portal_announcements", [
            """CREATE TABLE IF NOT EXISTS "PortalAnnouncements" ("Id" TEXT NOT NULL PRIMARY KEY, "Title" TEXT NOT NULL, "Content" TEXT NOT NULL, "Category" TEXT NOT NULL, "Publisher" TEXT NOT NULL, "IsPublished" INTEGER NOT NULL, "IsPinned" INTEGER NOT NULL, "StartsAt" TEXT NULL, "EndsAt" TEXT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL);""",
            """CREATE INDEX IF NOT EXISTS "IX_PortalAnnouncements_IsPublished_StartsAt_EndsAt" ON "PortalAnnouncements" ("IsPublished", "StartsAt", "EndsAt");"""
        ], cancellationToken);
        var portalColumns = await db.Database.SqlQueryRaw<string>("SELECT name AS \"Value\" FROM pragma_table_info('PortalAnnouncements')").ToListAsync(cancellationToken);
        await ApplyMigrationAsync("20261212_portal_rich_text",
            portalColumns.Contains("IsRichText") ? [] : ["ALTER TABLE \"PortalAnnouncements\" ADD COLUMN \"IsRichText\" INTEGER NOT NULL DEFAULT 0;"], cancellationToken);
        await ApplyMigrationAsync("20261210_file_preview_settings",
        [
            """
            CREATE TABLE IF NOT EXISTS "FilePreviewSettings" (
                "Id" TEXT NOT NULL PRIMARY KEY,
                "Enabled" INTEGER NOT NULL,
                "Mode" INTEGER NOT NULL,
                "Endpoint" TEXT NOT NULL,
                "PublicBaseUrl" TEXT NOT NULL,
                "CreatedAt" datetime(6) NOT NULL,
                "UpdatedAt" datetime(6) NOT NULL
            );
            """
        ], cancellationToken);
    }
}
