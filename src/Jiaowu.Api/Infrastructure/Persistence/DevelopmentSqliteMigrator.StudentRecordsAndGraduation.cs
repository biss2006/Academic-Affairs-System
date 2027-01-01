using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private async Task UpgradeStudentRecordsAndGraduationAsync(CancellationToken cancellationToken)
    {
        await ApplyMigrationAsync("20261201_student_identity_changes", new[] {
            "CREATE TABLE IF NOT EXISTS \"StudentIdentityChanges\" (\"Id\" TEXT NOT NULL PRIMARY KEY, \"StudentId\" TEXT NOT NULL, \"ChangesJson\" TEXT NOT NULL, \"Status\" INTEGER NOT NULL, \"PendingSlot\" TEXT NULL, \"ReviewComment\" TEXT NULL, \"ReviewedByUserId\" TEXT NULL, \"ReviewedAt\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL, \"UpdatedAt\" TEXT NOT NULL, FOREIGN KEY (\"StudentId\") REFERENCES \"Students\" (\"Id\") ON DELETE RESTRICT);",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_StudentIdentityChanges_StudentId_PendingSlot\" ON \"StudentIdentityChanges\" (\"StudentId\", \"PendingSlot\");"
        }, cancellationToken);
        await ApplyMigrationAsync("20261201_approval_review_events", new[] {
            "CREATE TABLE IF NOT EXISTS \"ApprovalReviewEvents\" (\"Id\" TEXT NOT NULL PRIMARY KEY, \"Type\" TEXT NOT NULL, \"ApprovalId\" TEXT NOT NULL, \"SecondaryId\" TEXT NULL, \"ReviewerUserId\" TEXT NOT NULL, \"ReviewedAt\" TEXT NOT NULL, \"Approved\" INTEGER NOT NULL, \"Comment\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL, \"UpdatedAt\" TEXT NOT NULL);",
            "CREATE INDEX IF NOT EXISTS \"IX_ApprovalReviewEvents_ReviewerUserId_ReviewedAt\" ON \"ApprovalReviewEvents\" (\"ReviewerUserId\", \"ReviewedAt\");",
            "CREATE INDEX IF NOT EXISTS \"IX_ApprovalReviewEvents_Type_ApprovalId_SecondaryId\" ON \"ApprovalReviewEvents\" (\"Type\", \"ApprovalId\", \"SecondaryId\");"
        }, cancellationToken);
        var reviewStageExists = await db.Database.SqlQueryRaw<int>(
            """SELECT COUNT(*) AS "Value" FROM pragma_table_info('ApprovalReviewEvents') WHERE name = 'Stage'""")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync("20261201_approval_review_stage", reviewStageExists ? Array.Empty<string>() : new[] {
            "ALTER TABLE \"ApprovalReviewEvents\" ADD COLUMN \"Stage\" TEXT NULL;"
        }, cancellationToken);

        await ApplyMigrationAsync("20261201_approval_application_windows", new[] {
            "CREATE TABLE IF NOT EXISTS \"ApprovalApplicationWindows\" (\"Id\" TEXT NOT NULL PRIMARY KEY, \"ApprovalType\" TEXT NOT NULL, \"StartsAtUtc\" TEXT NULL, \"EndsAtUtc\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL, \"UpdatedAt\" TEXT NOT NULL);",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_ApprovalApplicationWindows_ApprovalType\" ON \"ApprovalApplicationWindows\" (\"ApprovalType\");"
        }, cancellationToken);

        await ApplyMigrationAsync("20261121_notification_system_settings", new[] {
            "CREATE TABLE IF NOT EXISTS \"NotificationSystemSettings\" (\"Id\" TEXT NOT NULL PRIMARY KEY, \"EmailEnabled\" INTEGER NOT NULL, \"EmailFromAddress\" TEXT NOT NULL, \"EmailFromName\" TEXT NOT NULL, \"MaxAttempts\" INTEGER NOT NULL, \"CreatedAt\" TEXT NOT NULL, \"UpdatedAt\" TEXT NOT NULL);"
        }, cancellationToken);

        await ApplyMigrationAsync("20261121_business_settings", new[] {
            "CREATE TABLE IF NOT EXISTS \"BusinessSettings\" (\"Id\" TEXT NOT NULL PRIMARY KEY, \"BrandName\" TEXT NOT NULL, \"InstitutionName\" TEXT NOT NULL, \"ProductName\" TEXT NOT NULL, \"ShortName\" TEXT NOT NULL, \"Tagline\" TEXT NOT NULL, \"Description\" TEXT NOT NULL, \"IssuingOffice\" TEXT NOT NULL, \"DocumentNumberPrefix\" TEXT NOT NULL, \"GradeAppealWindowDays\" INTEGER NOT NULL, \"CreatedAt\" TEXT NOT NULL, \"UpdatedAt\" TEXT NOT NULL);"
        }, cancellationToken);

        await ApplyMigrationAsync("20261120_approval_archive_settings", new[] {
            "CREATE TABLE IF NOT EXISTS \"ApprovalArchiveSettings\" (\"Id\" TEXT NOT NULL PRIMARY KEY, \"ApprovalType\" TEXT NOT NULL, \"DepartmentsJson\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL, \"UpdatedAt\" TEXT NOT NULL);",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_ApprovalArchiveSettings_ApprovalType\" ON \"ApprovalArchiveSettings\" (\"ApprovalType\");"
        }, cancellationToken);

        await ApplyMigrationAsync("20261120_student_disciplines", new[]
        {
            "CREATE TABLE IF NOT EXISTS \"StudentDisciplines\" (\"Id\" TEXT NOT NULL PRIMARY KEY, \"StudentId\" TEXT NOT NULL, \"DisciplineType\" TEXT NOT NULL, \"Facts\" TEXT NOT NULL, \"Basis\" TEXT NOT NULL, \"DecisionNumber\" TEXT NOT NULL, \"DecisionAuthority\" TEXT NOT NULL, \"DecisionDate\" TEXT NOT NULL, \"EffectiveDate\" TEXT NOT NULL, \"State\" INTEGER NOT NULL, \"CreatedByUserId\" TEXT NOT NULL, \"SubmittedAt\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL, \"UpdatedAt\" TEXT NOT NULL, FOREIGN KEY (\"StudentId\") REFERENCES \"Students\" (\"Id\") ON DELETE RESTRICT);",
            "CREATE INDEX IF NOT EXISTS \"IX_StudentDisciplines_StudentId_State\" ON \"StudentDisciplines\" (\"StudentId\", \"State\");",
            "CREATE TABLE IF NOT EXISTS \"StudentDisciplineEvents\" (\"Id\" TEXT NOT NULL PRIMARY KEY, \"StudentDisciplineId\" TEXT NOT NULL, \"FromState\" INTEGER NOT NULL, \"ToState\" INTEGER NOT NULL, \"ActorUserId\" TEXT NOT NULL, \"OccurredAt\" TEXT NOT NULL, \"Comment\" TEXT NULL, \"CreatedAt\" TEXT NOT NULL, \"UpdatedAt\" TEXT NOT NULL, FOREIGN KEY (\"StudentDisciplineId\") REFERENCES \"StudentDisciplines\" (\"Id\") ON DELETE RESTRICT);",
            "CREATE INDEX IF NOT EXISTS \"IX_StudentDisciplineEvents_StudentDisciplineId_OccurredAt\" ON \"StudentDisciplineEvents\" (\"StudentDisciplineId\", \"OccurredAt\");"
        }, cancellationToken);

        await ApplyMigrationAsync("20261120_student_discipline_types", new[]
        {
            "CREATE TABLE IF NOT EXISTS \"StudentDisciplineTypes\" (\"Id\" TEXT NOT NULL PRIMARY KEY, \"Name\" TEXT NOT NULL, \"IsEnabled\" INTEGER NOT NULL, \"CreatedAt\" TEXT NOT NULL, \"UpdatedAt\" TEXT NOT NULL);",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_StudentDisciplineTypes_Name\" ON \"StudentDisciplineTypes\" (\"Name\");"
        }, cancellationToken);

        var disciplineSnapshotExists = await db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS \"Value\" FROM pragma_table_info('StudentDisciplineEvents') WHERE name = 'SnapshotJson'")
            .SingleAsync(cancellationToken) > 0;
        await ApplyMigrationAsync("20261120_student_discipline_snapshots", disciplineSnapshotExists ? Array.Empty<string>() : new[]
        {
            "ALTER TABLE \"StudentDisciplineEvents\" ADD COLUMN \"SnapshotJson\" TEXT NULL;"
        }, cancellationToken);

        await ApplyMigrationAsync(
            PeopleAndCoursesMigration,
            PeopleAndCoursesStatements,
            cancellationToken);
        await ApplyMigrationAsync(
            CurriculumPlansMigration,
            CurriculumPlansStatements,
            cancellationToken);
        await ApplyMigrationAsync(
            TeachingTasksMigration,
            TeachingTasksStatements,
            cancellationToken);
        await ApplyMigrationAsync(
            SchedulesMigration,
            SchedulesStatements,
            cancellationToken);
        var counselorColumnExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('AdministrativeClasses')
                WHERE name = 'CounselorUserId'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            ClassCounselorMigration,
            counselorColumnExists
                ? ClassCounselorStatements.Skip(1)
                : ClassCounselorStatements,
            cancellationToken);
        await ApplyMigrationAsync(
            CourseSelectionMigration,
            CourseSelectionStatements,
            cancellationToken);
        await ApplyMigrationAsync(
            GradesMigration,
            GradesStatements,
            cancellationToken);
        await ApplyMigrationAsync(ExamsMigration, ExamsStatements, cancellationToken);
        await ApplyMigrationAsync(
            StudentStatusChangesMigration,
            StudentStatusChangesStatements,
            cancellationToken);
        await ApplyMigrationAsync(
            StudentStatusChangeHistoryMigration,
            StudentStatusChangeHistoryStatements,
            cancellationToken);
        var affectedTermColumnExists = await db.Database.SqlQueryRaw<int>(
            """SELECT COUNT(*) AS "Value" FROM pragma_table_info('StudentStatusChanges') WHERE name = 'AffectedTermId'""")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(StudentStatusCourseEffectsMigration,
            affectedTermColumnExists ? StudentStatusCourseEffectsStatements.Skip(1) : StudentStatusCourseEffectsStatements,
            cancellationToken);
        var existingStatusColumns = await db.Database.SqlQueryRaw<string>(
            """SELECT name AS "Value" FROM pragma_table_info('StudentStatusChanges')""").ToListAsync(cancellationToken);
        var classTransitionStatements = new List<string>();
        if (!existingStatusColumns.Contains("OriginalClassId"))
            classTransitionStatements.Add("""ALTER TABLE "StudentStatusChanges" ADD COLUMN "OriginalClassId" TEXT NULL REFERENCES "AdministrativeClasses" ("Id") ON DELETE RESTRICT;""");
        if (!existingStatusColumns.Contains("TargetClassId"))
            classTransitionStatements.Add("""ALTER TABLE "StudentStatusChanges" ADD COLUMN "TargetClassId" TEXT NULL REFERENCES "AdministrativeClasses" ("Id") ON DELETE RESTRICT;""");
        classTransitionStatements.Add("""CREATE INDEX IF NOT EXISTS "IX_StudentStatusChanges_OriginalClassId" ON "StudentStatusChanges" ("OriginalClassId");""");
        classTransitionStatements.Add("""CREATE INDEX IF NOT EXISTS "IX_StudentStatusChanges_TargetClassId" ON "StudentStatusChanges" ("TargetClassId");""");
        await ApplyMigrationAsync(StudentStatusClassTransitionMigration, classTransitionStatements, cancellationToken);
        var serviceDateStatements = new List<string>();
        if (!existingStatusColumns.Contains("ServiceStartDate"))
            serviceDateStatements.Add("""ALTER TABLE "StudentStatusChanges" ADD COLUMN "ServiceStartDate" TEXT NULL;""");
        if (!existingStatusColumns.Contains("DischargeDate"))
            serviceDateStatements.Add("""ALTER TABLE "StudentStatusChanges" ADD COLUMN "DischargeDate" TEXT NULL;""");
        await ApplyMigrationAsync(StudentStatusServiceDatesMigration, serviceDateStatements, cancellationToken);
        var receivingCollegeStatements = new List<string>();
        if (!existingStatusColumns.Contains("ReceivingCollegeId"))
            receivingCollegeStatements.Add("""ALTER TABLE "StudentStatusChanges" ADD COLUMN "ReceivingCollegeId" TEXT NULL;""");
        if (!existingStatusColumns.Contains("ReceivingCollegeReviewerId"))
            receivingCollegeStatements.Add("""ALTER TABLE "StudentStatusChanges" ADD COLUMN "ReceivingCollegeReviewerId" TEXT NULL;""");
        if (!existingStatusColumns.Contains("ReceivingCollegeReviewedAt"))
            receivingCollegeStatements.Add("""ALTER TABLE "StudentStatusChanges" ADD COLUMN "ReceivingCollegeReviewedAt" TEXT NULL;""");
        if (!existingStatusColumns.Contains("ReceivingCollegeReviewComment"))
            receivingCollegeStatements.Add("""ALTER TABLE "StudentStatusChanges" ADD COLUMN "ReceivingCollegeReviewComment" TEXT NULL;""");
        await ApplyMigrationAsync(StudentStatusReceivingCollegeMigration, receivingCollegeStatements, cancellationToken);
        await ApplyMigrationAsync(StudentStatusInitiatorMigration,
            existingStatusColumns.Contains("SubmittedByUserId") ? [] :
                ["""ALTER TABLE "StudentStatusChanges" ADD COLUMN "SubmittedByUserId" TEXT NULL;"""], cancellationToken);
        await ApplyMigrationAsync(StudentStatusGradeArchiveMigration, StudentStatusGradeArchiveStatements, cancellationToken);
        await ApplyMigrationAsync(StudentMilitaryDischargeMigration, StudentMilitaryDischargeStatements, cancellationToken);
        await ApplyMigrationAsync(StudentStatusExperimentEffectMigration, StudentStatusExperimentEffectStatements, cancellationToken);
        var experimentEffectColumns = await db.Database.SqlQueryRaw<string>(
            """SELECT name AS "Value" FROM pragma_table_info('StudentStatusChangeExperimentEffects')""").ToListAsync(cancellationToken);
        var experimentAuditStatements = new List<string>();
        if (!experimentEffectColumns.Contains("CancelledByUserId"))
            experimentAuditStatements.Add("""ALTER TABLE "StudentStatusChangeExperimentEffects" ADD COLUMN "CancelledByUserId" TEXT NULL;""");
        if (!experimentEffectColumns.Contains("Reason"))
            experimentAuditStatements.Add("""ALTER TABLE "StudentStatusChangeExperimentEffects" ADD COLUMN "Reason" TEXT NULL;""");
        await ApplyMigrationAsync(StudentStatusExperimentAuditMigration, experimentAuditStatements, cancellationToken);
        await ApplyMigrationAsync(
            GraduationAuditsMigration,
            GraduationAuditsStatements,
            cancellationToken);
        await ApplyMigrationAsync(
            DegreeAwardsMigration,
            DegreeAwardsStatements,
            cancellationToken);
        var degreeThesisColumns = new (string Table, string Name, string Definition)[] {
            ("DegreeAwardBatches", "ThesisRequirement", "INTEGER NOT NULL DEFAULT 0"),
            ("DegreeAwardResults", "ThesisProjectId", "TEXT NULL"), ("DegreeAwardResults", "ThesisTitle", "TEXT NULL"),
            ("DegreeAwardResults", "ThesisScore", "TEXT NULL"), ("DegreeAwardResults", "ThesisPublishedAt", "datetime(6) NULL"),
            ("DegreeAwardResults", "ThesisStatus", "INTEGER NOT NULL DEFAULT 0")
        };
        var degreeThesisStatements = new List<string>();
        foreach (var table in degreeThesisColumns.GroupBy(x => x.Table))
        {
            var existing = await db.Database.SqlQuery<string>($"SELECT name AS \"Value\" FROM pragma_table_info({table.Key})").ToListAsync(cancellationToken);
            degreeThesisStatements.AddRange(table.Where(x => !existing.Contains(x.Name)).Select(x => $"ALTER TABLE {x.Table} ADD COLUMN {x.Name} {x.Definition};"));
        }
        await ApplyMigrationAsync("20261212_degree_thesis_requirement", degreeThesisStatements, cancellationToken);
        var calculationColumns = new List<string>();
        foreach (var table in new[] { "GraduationAuditBatches", "DegreeAwardBatches" })
        {
            var existing = await db.Database.SqlQuery<string>($"SELECT name AS \"Value\" FROM pragma_table_info({table})").ToListAsync(cancellationToken);
            if (!existing.Contains("CalculationRequestedByUserId"))
                calculationColumns.Add($"ALTER TABLE {table} ADD COLUMN CalculationRequestedByUserId TEXT NULL;");
            if (!existing.Contains("CalculationStatus"))
                calculationColumns.Add($"ALTER TABLE {table} ADD COLUMN CalculationStatus INTEGER NOT NULL DEFAULT 0;");
            if (!existing.Contains("CalculationError"))
                calculationColumns.Add($"ALTER TABLE {table} ADD COLUMN CalculationError TEXT NULL;");
        }
        foreach (var (table, column, definition) in new[]
        {
            ("DegreeAwardBatches", "EnrollmentYear", "INTEGER NOT NULL DEFAULT 0"),
            ("GraduationAuditResults", "MissingCourseNamesEn", "TEXT NULL"),
            ("DegreeAwardResults", "ExceptionReasonEn", "TEXT NULL"),
            ("DegreeAwardResults", "GraduationConclusionSnapshot", "INTEGER NULL")
        })
        {
            var exists = await db.Database.SqlQuery<int>($"SELECT COUNT(*) AS \"Value\" FROM pragma_table_info({table}) WHERE name = {column}")
                .AnyAsync(value => value > 0, cancellationToken);
            if (!exists) calculationColumns.Add($"ALTER TABLE {table} ADD COLUMN {column} {definition};");
        }
        // Older SQLite databases predate parallel audits and still require a source row.
        var requiresAudit = await db.Database.SqlQueryRaw<int>(
            """SELECT "notnull" AS "Value" FROM pragma_table_info('DegreeAwardResults') WHERE name = 'GraduationAuditResultId'""")
            .AnyAsync(value => value == 1, cancellationToken);
        if (requiresAudit)
            calculationColumns.Add("ALTER TABLE DegreeAwardResults ALTER COLUMN GraduationAuditResultId DROP NOT NULL;");
        await ApplyMigrationAsync("GraduationCalculationSnapshots", calculationColumns, cancellationToken);
        await ApplyMigrationAsync(
            GraduationClearanceMigration,
            GraduationClearanceStatements,
            cancellationToken);
    }
}
