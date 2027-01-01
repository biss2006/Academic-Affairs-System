using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private async Task UpgradeSchedulingAndCampusServicesAsync(CancellationToken cancellationToken)
    {
        var scheduleOptimizationSettingsExist = await db.Database
            .SqlQueryRaw<int>(
                "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'ScheduleOptimizationSettings'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            ScheduleOptimizationSettingsMigration,
            scheduleOptimizationSettingsExist ? [] : ScheduleOptimizationSettingsStatements,
            cancellationToken);
        var scheduleConstraintColumns = (await db.Database.SqlQueryRaw<string>(
                "SELECT name AS \"Value\" FROM pragma_table_info('TeachingTaskScheduleConstraints')")
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var scheduleOptimizationColumns = (await db.Database.SqlQueryRaw<string>(
                "SELECT name AS \"Value\" FROM pragma_table_info('ScheduleOptimizationSettings')")
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var scheduleGeneticPreferenceStatements = new List<string>();
        if (!scheduleConstraintColumns.Contains("PreferredDayOfWeeks"))
            scheduleGeneticPreferenceStatements.Add(ScheduleGeneticPreferencesStatements[0]);
        if (!scheduleConstraintColumns.Contains("PreferredEarliestPeriod"))
            scheduleGeneticPreferenceStatements.Add(ScheduleGeneticPreferencesStatements[1]);
        if (!scheduleConstraintColumns.Contains("PreferredLatestPeriod"))
            scheduleGeneticPreferenceStatements.Add(ScheduleGeneticPreferencesStatements[2]);
        if (!scheduleOptimizationColumns.Contains("CoursePreferenceWeight"))
            scheduleGeneticPreferenceStatements.Add(ScheduleGeneticPreferencesStatements[3]);
        await ApplyMigrationAsync(
            ScheduleGeneticPreferencesMigration,
            scheduleGeneticPreferenceStatements,
            cancellationToken);
        var geneticSearchColumns = (await db.Database.SqlQueryRaw<string>(
                "SELECT name AS \"Value\" FROM pragma_table_info('ScheduleOptimizationSettings')")
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var geneticSearchSettingStatements = new List<string>();
        if (!geneticSearchColumns.Contains("GeneticPopulationSize"))
            geneticSearchSettingStatements.Add(ScheduleGeneticSearchSettingsStatements[0]);
        if (!geneticSearchColumns.Contains("GeneticGenerationCount"))
            geneticSearchSettingStatements.Add(ScheduleGeneticSearchSettingsStatements[1]);
        if (!geneticSearchColumns.Contains("GeneticMutationRatePercent"))
            geneticSearchSettingStatements.Add(ScheduleGeneticSearchSettingsStatements[2]);
        await ApplyMigrationAsync(
            ScheduleGeneticSearchSettingsMigration,
            geneticSearchSettingStatements,
            cancellationToken);
        var automaticScheduleJobColumns = (await db.Database.SqlQueryRaw<string>(
                "SELECT name AS \"Value\" FROM pragma_table_info('AutomaticScheduleJobs')")
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var automaticScheduleGeneticProgressStatements = new List<string>();
        if (!automaticScheduleJobColumns.Contains("CurrentGeneration"))
            automaticScheduleGeneticProgressStatements.Add(
                AutomaticScheduleGeneticProgressStatements[0]);
        if (!automaticScheduleJobColumns.Contains("TotalGenerations"))
            automaticScheduleGeneticProgressStatements.Add(
                AutomaticScheduleGeneticProgressStatements[1]);
        await ApplyMigrationAsync(
            AutomaticScheduleGeneticProgressMigration,
            automaticScheduleGeneticProgressStatements,
            cancellationToken);
        var classroomColumns = (await db.Database.SqlQueryRaw<string>(
                "SELECT name AS \"Value\" FROM pragma_table_info('Classrooms')")
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        await ApplyMigrationAsync(
            ClassroomFloorAccessibilityMigration,
            classroomColumns.Contains("Floor") ? [] : ClassroomFloorAccessibilityStatements,
            cancellationToken);
        var enrollmentColumns = (await db.Database.SqlQueryRaw<string>(
                "SELECT name AS \"Value\" FROM pragma_table_info('CourseEnrollments')")
            .ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var equivalencyRuleTableExists = await db.Database.SqlQueryRaw<int>(
                "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'CourseEquivalencyRules'")
            .AnyAsync(value => value > 0, cancellationToken);
        var substitutionColumns = (await db.Database.SqlQueryRaw<string>(
                "SELECT name AS \"Value\" FROM pragma_table_info('CourseSubstitutions')")
            .ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var equivalencyStatements = new List<string>();
        if (!equivalencyRuleTableExists) equivalencyStatements.Add(CourseEquivalencyRulesAndWaitlistAuditStatements[0]);
        if (!substitutionColumns.Contains("CourseEquivalencyRuleId")) equivalencyStatements.Add(CourseEquivalencyRulesAndWaitlistAuditStatements[1]);
        if (!enrollmentColumns.Contains("WaitlistResolvedAt")) equivalencyStatements.Add(CourseEquivalencyRulesAndWaitlistAuditStatements[2]);
        if (!enrollmentColumns.Contains("WaitlistResolutionReason")) equivalencyStatements.Add(CourseEquivalencyRulesAndWaitlistAuditStatements[3]);
        await ApplyMigrationAsync(CourseEquivalencyRulesAndWaitlistAuditMigration, equivalencyStatements, cancellationToken);
        var routeStatements = new List<string>
        {
            "CREATE TABLE IF NOT EXISTS \"ApprovalRouteSettings\" (\"Id\" TEXT NOT NULL PRIMARY KEY, \"Type\" TEXT NOT NULL, \"ReviewerRole\" TEXT NOT NULL, \"CreatedAt\" TEXT NOT NULL, \"UpdatedAt\" TEXT NOT NULL);",
            "CREATE UNIQUE INDEX IF NOT EXISTS \"IX_ApprovalRouteSettings_Type\" ON \"ApprovalRouteSettings\" (\"Type\");"
        };
        foreach (var table in new[] { "CourseExemptions", "DeferredExams", "CourseSubstitutions" })
        {
            var columns = await db.Database.SqlQuery<string>($"SELECT name AS \"Value\" FROM pragma_table_info({table})")
                .ToListAsync(cancellationToken);
            if (!columns.Contains("ReviewerRoleSnapshot", StringComparer.OrdinalIgnoreCase))
                routeStatements.Add($"ALTER TABLE \"{table}\" ADD COLUMN \"ReviewerRoleSnapshot\" TEXT NULL;");
        }
        await ApplyMigrationAsync(ApprovalRouteSettingsMigration, routeStatements, cancellationToken);
        var venueDisplayAnnouncementsExist = await db.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'VenueDisplayAnnouncements'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            VenueDisplayAnnouncementsMigration,
            venueDisplayAnnouncementsExist ? [] : VenueDisplayAnnouncementStatements,
            cancellationToken);
        var gradeAnalyticsCommentsExist = await db.Database
            .SqlQueryRaw<int>(
                "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'GradeAnalyticsComments'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            GradeAnalyticsCommentsMigration,
            gradeAnalyticsCommentsExist ? [] : GradeAnalyticsCommentStatements,
            cancellationToken);
        var campusRegistrationProjectsExist = await db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'CampusRegistrationProjects'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(CampusRegistrationPaymentsMigration,
            campusRegistrationProjectsExist ? [] : CampusRegistrationPaymentStatements, cancellationToken);
        var campusWalletAccountsExist = await db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'CampusWalletAccounts'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(CampusWalletBalancesMigration,
            campusWalletAccountsExist ? [] : CampusWalletBalanceStatements, cancellationToken);
        var tuitionExists = await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'TuitionBills'").AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(TuitionBillingMigration, tuitionExists ? [] : TuitionBillingStatements, cancellationToken);
        await ApplyMigrationAsync("20261114_fee_catalog", [
            """CREATE TABLE IF NOT EXISTS "FeeCatalogItems" ("Id" TEXT NOT NULL PRIMARY KEY, "Name" TEXT NOT NULL, "Description" TEXT NULL, "PresetAmountsJson" TEXT NOT NULL, "AllowCustomAmount" INTEGER NOT NULL, "IsEnabled" INTEGER NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL);""",
            """CREATE TABLE IF NOT EXISTS "FeeCatalogPayments" ("Id" TEXT NOT NULL PRIMARY KEY, "FeeCatalogItemId" TEXT NOT NULL, "StudentId" TEXT NOT NULL, "RequestId" TEXT NOT NULL, "ItemName" TEXT NOT NULL, "Amount" TEXT NOT NULL, "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL, FOREIGN KEY("FeeCatalogItemId") REFERENCES "FeeCatalogItems"("Id") ON DELETE RESTRICT, FOREIGN KEY("StudentId") REFERENCES "Students"("Id") ON DELETE RESTRICT);""",
            """CREATE INDEX IF NOT EXISTS "IX_FeeCatalogPayments_FeeCatalogItemId" ON "FeeCatalogPayments" ("FeeCatalogItemId");""",
            """CREATE INDEX IF NOT EXISTS "IX_FeeCatalogPayments_StudentId_CreatedAt" ON "FeeCatalogPayments" ("StudentId", "CreatedAt");""",
            """CREATE UNIQUE INDEX IF NOT EXISTS "IX_FeeCatalogPayments_StudentId_RequestId" ON "FeeCatalogPayments" ("StudentId", "RequestId");"""
        ], cancellationToken);
        var archiveStatements = new List<string>();
        foreach (var table in new[] { "Teachers", "Students", "Courses", "GradeSheets", "AcademicTerms" })
        {
            foreach (var (column, type) in new[] { ("IsArchived", "INTEGER NOT NULL DEFAULT 0"), ("ArchivedAt", "TEXT NULL"), ("ArchivedByUserId", "TEXT NULL"), ("ArchiveReason", "TEXT NULL") })
            {
                var exists = await db.Database.SqlQuery<int>(
                    $"SELECT COUNT(*) AS Value FROM pragma_table_info({table}) WHERE name = {column}")
                    .AnyAsync(x => x > 0, cancellationToken);
                if (!exists) archiveStatements.Add($"ALTER TABLE {table} ADD COLUMN {column} {type};");
            }
            archiveStatements.Add($"CREATE INDEX IF NOT EXISTS IX_{table}_IsArchived ON {table} (IsArchived);");
        }
        archiveStatements.Add("CREATE TABLE IF NOT EXISTS ArchiveEvents (Id TEXT NOT NULL PRIMARY KEY, Kind TEXT NOT NULL, EntityId TEXT NOT NULL, IsArchived INTEGER NOT NULL, ActorUserId TEXT NOT NULL, ActorName TEXT NULL, Reason TEXT NOT NULL, CreatedAt TEXT NOT NULL, UpdatedAt TEXT NOT NULL);");
        archiveStatements.Add("CREATE INDEX IF NOT EXISTS IX_ArchiveEvents_Kind_EntityId_CreatedAt ON ArchiveEvents (Kind, EntityId, CreatedAt);");
        await ApplyMigrationAsync("20260905_unified_archiving", archiveStatements, cancellationToken);
        var physicalFitnessExists = await db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'PhysicalTestBatches'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            PhysicalFitnessMigration,
            physicalFitnessExists ? [] : PhysicalFitnessStatements,
            cancellationToken);
        await ApplyMigrationAsync(
            UnifiedPluginPlatformMigration,
            UnifiedPluginPlatformStatements,
            cancellationToken);
        await ApplyMigrationAsync(
            PluginPackagesAndSdkMigration,
            PluginPackagesAndSdkStatements,
            cancellationToken);
        var courseColumns = (await db.Database.SqlQueryRaw<string>(
                "SELECT name AS \"Value\" FROM pragma_table_info('Courses')")
            .ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var gradeSheetColumns = (await db.Database.SqlQueryRaw<string>(
                "SELECT name AS \"Value\" FROM pragma_table_info('GradeSheets')")
            .ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var gradeRecordColumns = (await db.Database.SqlQueryRaw<string>(
                "SELECT name AS \"Value\" FROM pragma_table_info('GradeRecords')")
            .ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var gradeEvaluationStatements = new List<string>();
        if (!courseColumns.Contains("GradeEvaluationMethod"))
            gradeEvaluationStatements.Add("ALTER TABLE Courses ADD COLUMN GradeEvaluationMethod INTEGER NOT NULL DEFAULT 1;");
        if (!gradeSheetColumns.Contains("EvaluationMethod"))
            gradeEvaluationStatements.Add("ALTER TABLE GradeSheets ADD COLUMN EvaluationMethod INTEGER NOT NULL DEFAULT 1;");
        if (!gradeRecordColumns.Contains("Result"))
            gradeEvaluationStatements.Add("ALTER TABLE GradeRecords ADD COLUMN Result INTEGER NULL;");
        if (!gradeRecordColumns.Contains("IsPassed"))
        {
            gradeEvaluationStatements.Add("ALTER TABLE GradeRecords ADD COLUMN IsPassed INTEGER NULL;");
            gradeEvaluationStatements.Add("UPDATE GradeRecords SET IsPassed = CASE WHEN ExamStatus = 4 THEN 1 WHEN TotalScore >= 60 THEN 1 WHEN TotalScore < 60 THEN 0 ELSE NULL END;");
        }
        await ApplyMigrationAsync(
            CourseGradeEvaluationMethodsMigration,
            gradeEvaluationStatements,
            cancellationToken);
        await ApplyMigrationAsync(
            UserNavigationPreferencesMigration,
            UserNavigationPreferencesStatements,
            cancellationToken);
        var hasMakeupRequester = await db.Database.SqlQueryRaw<int>(
                """SELECT COUNT(*) AS "Value" FROM pragma_table_info('MakeupExamAutoJobs') WHERE name = 'RequestedByUserId'""")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            "MakeupExamAutoRequester",
            hasMakeupRequester ? [] : ["ALTER TABLE MakeupExamAutoJobs ADD COLUMN RequestedByUserId TEXT NULL;"],
            cancellationToken);
        var examSignInExportJobColumns = (await db.Database.SqlQueryRaw<string>(
                "SELECT name AS \"Value\" FROM pragma_table_info('ExamSignInExportJobs')")
            .ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        await ApplyMigrationAsync(
            ExamSignInExportFiltersMigration,
            examSignInExportJobColumns.Contains("FilterJson")
                ? []
                : ["ALTER TABLE ExamSignInExportJobs ADD COLUMN FilterJson TEXT NULL;"],
            cancellationToken);
        var gradeAppealsExist = await db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'GradeAppeals'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            GradeAppealsMigration,
            gradeAppealsExist ? [] : GradeAppealStatements,
            cancellationToken);
        var teachingMonitoringSettingsExist = await db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'TeachingMonitoringSettings'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            TeachingMonitoringWorkflowMigration,
            teachingMonitoringSettingsExist ? [] : TeachingMonitoringWorkflowStatements,
            cancellationToken);
        var notificationDeliveryExists = await db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'NotificationDeliveries'")
            .AnyAsync(value => value > 0, cancellationToken);
        var notificationColumns = (await db.Database.SqlQueryRaw<string>(
                "SELECT name AS \"Value\" FROM pragma_table_info('Notifications')")
            .ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var notificationDeliveryStatements = new List<string>();
        if (!notificationColumns.Contains("ExternalDeliveryPlannedAt"))
        {
            notificationDeliveryStatements.Add(
                "ALTER TABLE Notifications ADD COLUMN ExternalDeliveryPlannedAt TEXT NULL;");
            notificationDeliveryStatements.Add(
                "UPDATE Notifications SET ExternalDeliveryPlannedAt = strftime('%Y-%m-%d %H:%M:%f', 'now') WHERE ExternalDeliveryPlannedAt IS NULL;");
            notificationDeliveryStatements.Add(
                "CREATE INDEX IX_Notifications_ExternalDeliveryPlannedAt_CreatedAt ON Notifications (ExternalDeliveryPlannedAt, CreatedAt);");
        }
        if (!notificationDeliveryExists)
            notificationDeliveryStatements.AddRange(MultiChannelNotificationStatements);
        await ApplyMigrationAsync(
            MultiChannelNotificationsMigration,
            notificationDeliveryStatements,
            cancellationToken);
        await ApplyMigrationAsync("20261211_notification_translations",
            [
                """
                CREATE TABLE IF NOT EXISTS "NotificationTranslations" (
                    "NotificationId" TEXT NOT NULL,
                    "Culture" TEXT NOT NULL,
                    "Title" TEXT NOT NULL,
                    "Content" TEXT NOT NULL,
                    PRIMARY KEY ("NotificationId", "Culture"),
                    FOREIGN KEY ("NotificationId") REFERENCES "Notifications" ("Id") ON DELETE CASCADE
                );
                """
            ], cancellationToken);
        var notificationPreferenceColumns = await db.Database.SqlQueryRaw<string>(
                "SELECT name AS \"Value\" FROM pragma_table_info('NotificationPreferences')")
            .ToListAsync(cancellationToken);
        await ApplyMigrationAsync("20261211_notification_delivery_culture",
            notificationPreferenceColumns.Contains("DeliveryCulture", StringComparer.OrdinalIgnoreCase)
                ? []
                : ["ALTER TABLE NotificationPreferences ADD COLUMN DeliveryCulture TEXT NULL;"],
            cancellationToken);
        var importBatchesExist = await db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'DataImportBatches'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            ImportDataQualityCenterMigration,
            importBatchesExist ? [] : ImportDataQualityCenterStatements,
            cancellationToken);
        var tuitionSnapshotColumns = (await db.Database.SqlQueryRaw<string>(
            "SELECT name AS \"Value\" FROM pragma_table_info('TuitionBills')")
            .ToListAsync(cancellationToken)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var tuitionSnapshotStatements = new List<string>();
        if (!tuitionSnapshotColumns.Contains("CurrentCreditSnapshotId"))
            tuitionSnapshotStatements.Add("ALTER TABLE TuitionBills ADD COLUMN CurrentCreditSnapshotId TEXT NULL;");
        tuitionSnapshotStatements.Add("CREATE TABLE IF NOT EXISTS TuitionCreditSnapshots (Id TEXT NOT NULL PRIMARY KEY, TuitionBillId TEXT NOT NULL, CreditCount TEXT NOT NULL, CreditFee TEXT NOT NULL, CreditUnitPrice TEXT NOT NULL, CalculatedByUserId TEXT NULL, CalculatedAt TEXT NOT NULL, CoursesJson TEXT NOT NULL, CreatedAt TEXT NOT NULL, UpdatedAt TEXT NOT NULL, FOREIGN KEY (TuitionBillId) REFERENCES TuitionBills(Id) ON DELETE CASCADE);");
        tuitionSnapshotStatements.Add("CREATE INDEX IF NOT EXISTS IX_TuitionCreditSnapshots_TuitionBillId_CalculatedAt ON TuitionCreditSnapshots (TuitionBillId, CalculatedAt);");
        await ApplyMigrationAsync("20261121_81_tuition_credit_snapshots", tuitionSnapshotStatements, cancellationToken);
        var passkeyCeremoniesExist = await db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'PasskeyCeremonyStates'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            PasskeyCeremonyStatesMigration,
            passkeyCeremoniesExist ? [] : PasskeyCeremonyStatesStatements,
            cancellationToken);

        var schedulingPreferenceColumns = new (string Name, int DefaultValue)[]
        {
            (nameof(ScheduleOptimizationSettings.TeacherGapWeight), ScheduleOptimizationSettings.DefaultTeacherGapWeight),
            (nameof(ScheduleOptimizationSettings.DailyOverloadWeight), ScheduleOptimizationSettings.DefaultDailyOverloadWeight),
            (nameof(ScheduleOptimizationSettings.CrossCampusTransferWeight), ScheduleOptimizationSettings.DefaultCrossCampusTransferWeight),
            (nameof(ScheduleOptimizationSettings.LongBreakWeight), ScheduleOptimizationSettings.DefaultLongBreakWeight)
        };
        await ApplyMigrationAsync(
            "20261204_82_schedule_quality_preferences",
            schedulingPreferenceColumns.Where(column => !scheduleOptimizationColumns.Contains(column.Name))
                .Select(column =>
                    $"ALTER TABLE ScheduleOptimizationSettings ADD COLUMN {column.Name} INTEGER NOT NULL DEFAULT {column.DefaultValue};"),
            cancellationToken);

        var schedulingThresholdColumns = new (string Name, int DefaultValue)[]
        {
            (nameof(ScheduleOptimizationSettings.DailyPeriodTarget), 6),
            (nameof(ScheduleOptimizationSettings.ClassConsecutivePeriodTarget), 4),
            (nameof(ScheduleOptimizationSettings.CrossCampusTransferMinutes), 30),
            (nameof(ScheduleOptimizationSettings.LongBreakMinutes), 60)
        };
        await ApplyMigrationAsync(
            "20261204_83_schedule_quality_thresholds",
            schedulingThresholdColumns.Where(column => !scheduleOptimizationColumns.Contains(column.Name))
                .Select(column =>
                    $"ALTER TABLE ScheduleOptimizationSettings ADD COLUMN {column.Name} INTEGER NOT NULL DEFAULT {column.DefaultValue};"),
            cancellationToken);
        await ApplyMigrationAsync("20261210_graduation_theses", GraduationThesisStatements, cancellationToken);
    }
}
