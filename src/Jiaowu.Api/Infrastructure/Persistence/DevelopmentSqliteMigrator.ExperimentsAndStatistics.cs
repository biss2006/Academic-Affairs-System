using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private async Task UpgradeExperimentsAndStatisticsAsync(CancellationToken cancellationToken)
    {
        var experimentProjectsExist = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM sqlite_master
                WHERE type = 'table' AND name = 'ExperimentProjects'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            ExperimentManagementMigration,
            experimentProjectsExist ? [] : ExperimentManagementStatements,
            cancellationToken);

        var gradeItemSourceExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('GradeItems')
                WHERE name = 'SourceType'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        var experimentGradeSheetsExist = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM sqlite_master
                WHERE type = 'table' AND name = 'ExperimentGradeSheets'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            ExperimentGradeManagementMigration,
            (gradeItemSourceExists
                    ? []
                    : ExperimentGradeItemSourceStatements)
                .Concat(experimentGradeSheetsExist
                    ? []
                    : ExperimentGradeManagementStatements),
            cancellationToken);
        await ApplyMigrationAsync(
            AppUpdateReleasesMigration,
            AppUpdateReleasesStatements,
            cancellationToken);
        var scheduleEntryKindExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('ScheduleEntries')
                WHERE name = 'Kind'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            IntegratedExperimentSchedulingMigration,
            scheduleEntryKindExists
                ? []
                : IntegratedExperimentSchedulingStatements,
            cancellationToken);
        await ApplyMigrationAsync(
            RefreshSessionsMigration,
            RefreshSessionsStatements,
            cancellationToken);
        var studentPersonalProfileExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('Students')
                WHERE name = 'SpecialTags'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            StudentPersonalProfileMigration,
            studentPersonalProfileExists ? [] : StudentPersonalProfileStatements,
            cancellationToken);
        var otherExamCodeExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('OtherExamBatches')
                WHERE name = 'ExamCode'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        var otherExamBatchExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM sqlite_master
                WHERE type = 'table' AND name = 'OtherExamBatches'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            OtherExamResultsMigration,
            !otherExamBatchExists
                ? OtherExamResultsStatements.Skip(1)
                : otherExamCodeExists
                    ? OtherExamResultsStatements.Skip(1)
                    : OtherExamResultsStatements,
            cancellationToken);
        await ApplyMigrationAsync(
            CourseGradeStatisticsMigration,
            CourseGradeStatisticsStatements,
            cancellationToken);
        var courseGradeStatisticColumns = (await db.Database
            .SqlQueryRaw<string>(
                """
                SELECT name AS "Value"
                FROM pragma_table_info('CourseGradeStatistics')
                """)
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missingDistributionStatements = CourseGradeDistributionColumns
            .Select((column, index) => new { column, index })
            .Where(x => !courseGradeStatisticColumns.Contains(x.column))
            .Select(x => CourseGradeDistributionStatements[x.index]);
        await ApplyMigrationAsync(
            CourseGradeDistributionMigration,
            missingDistributionStatements,
            cancellationToken);
        await ApplyMigrationAsync(
            TeachingTaskGradeAnalyticsMigration,
            TeachingTaskGradeAnalyticsStatements,
            cancellationToken);
        var gradeRefreshSettingsExist = await db.Database
            .SqlQueryRaw<int>(
                "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'CourseGradeStatisticsRefreshSettings'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            CourseGradeStatisticsRefreshSettingsMigration,
            gradeRefreshSettingsExist ? [] : CourseGradeStatisticsRefreshSettingsStatements,
            cancellationToken);
        var swaggerSettingsExist = await db.Database
            .SqlQueryRaw<int>(
                "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'SystemFeatureSettings'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            SwaggerDocumentationSettingMigration,
            swaggerSettingsExist ? [] : SwaggerDocumentationSettingStatements,
            cancellationToken);
        var experimentClassroomConstraintsExist = await db.Database
            .SqlQueryRaw<int>(
                "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'TeachingTaskAllowedExperimentClassrooms'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            ExperimentClassroomConstraintsMigration,
            experimentClassroomConstraintsExist ? [] : ExperimentClassroomConstraintStatements,
            cancellationToken);
        var experimentScopeColumns = (await db.Database.SqlQueryRaw<string>(
                "SELECT name AS \"Value\" FROM pragma_table_info('TeachingTaskScheduleConstraints')")
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        await ApplyMigrationAsync(
            SeparateExperimentClassroomScopeMigration,
            experimentScopeColumns.Contains("ExperimentRequiredCampusId")
                ? []
                : SeparateExperimentClassroomScopeStatements,
            cancellationToken);
        var courseGroupsExist = await db.Database
            .SqlQueryRaw<int>(
                "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'CourseGroups'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            ReusableCourseGroupsMigration,
            courseGroupsExist ? [] : ReusableCourseGroupsStatements,
            cancellationToken);
        var experimentCourseGradesExist = await db.Database
            .SqlQueryRaw<int>(
                "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'ExperimentCourseGrades'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            ExperimentCourseGradesMigration,
            experimentCourseGradesExist ? [] : ExperimentCourseGradesStatements,
            cancellationToken);
        await ApplyMigrationAsync(
            NotificationInboxIndexesMigration,
            NotificationInboxIndexesStatements,
            cancellationToken);
        var experimentProjectColumns = (await db.Database.SqlQueryRaw<string>(
                "SELECT name AS \"Value\" FROM pragma_table_info('ExperimentProjects')")
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var experimentSessionInstructorsExist = await db.Database
            .SqlQueryRaw<int>(
                "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'ExperimentSessionInstructors'")
            .AnyAsync(value => value > 0, cancellationToken);
        var selfScheduledExperimentSelectionStatements = new List<string>();
        if (!experimentProjectColumns.Contains("SelectionStartsAt"))
            selfScheduledExperimentSelectionStatements.Add(SelfScheduledExperimentSelectionStatements[0]);
        if (!experimentProjectColumns.Contains("SelectionEndsAt"))
            selfScheduledExperimentSelectionStatements.Add(SelfScheduledExperimentSelectionStatements[1]);
        if (!experimentSessionInstructorsExist)
            selfScheduledExperimentSelectionStatements.AddRange(SelfScheduledExperimentSelectionStatements.Skip(2));
        await ApplyMigrationAsync(
            SelfScheduledExperimentSelectionMigration,
            selfScheduledExperimentSelectionStatements,
            cancellationToken);
        var courseSelectionRoundColumns = (await db.Database.SqlQueryRaw<string>(
                "SELECT name AS \"Value\" FROM pragma_table_info('CourseSelectionRounds')")
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        await ApplyMigrationAsync(
            RetakeOnlyCourseSelectionScopeMigration,
            courseSelectionRoundColumns.Contains("Scope")
                ? []
                : RetakeOnlyCourseSelectionScopeStatements,
            cancellationToken);
        var studentAcademicStatisticsExist = await db.Database
            .SqlQueryRaw<int>(
                "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'StudentAcademicStatistics'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            StudentAcademicStatisticsMigration,
            studentAcademicStatisticsExist ? [] : StudentAcademicStatisticsStatements,
            cancellationToken);
    }
}
