using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private async Task UpgradeAcademicWorkflowsAsync(CancellationToken cancellationToken)
    {
        var approvalTablesExist = await db.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'CourseExemptions'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            ApprovalTablesMigration,
            approvalTablesExist ? [] : ApprovalTableStatements,
            cancellationToken);

        var warningRulesExist = await db.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'WarningRules'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            AcademicWarningsMigration,
            warningRulesExist ? [] : AcademicWarningStatements,
            cancellationToken);

        var academicRiskCasesExist = await db.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'AcademicRiskCases'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            AcademicRiskDispositionWorkflowMigration,
            academicRiskCasesExist ? [] : AcademicRiskDispositionWorkflowStatements,
            cancellationToken);

        var academicCalendarEventsExist = await db.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'AcademicCalendarEvents'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            AcademicCalendarEventsMigration,
            academicCalendarEventsExist ? [] : AcademicCalendarEventsStatements,
            cancellationToken);
        var academicCalendarColumns = (await db.Database
            .SqlQueryRaw<string>("SELECT name AS \"Value\" FROM pragma_table_info('AcademicCalendarEvents')")
            .ToListAsync(cancellationToken))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var academicCalendarHolidaySourceStatements = new List<string>();
        if (!academicCalendarColumns.Contains("Source"))
            academicCalendarHolidaySourceStatements.Add(AcademicCalendarHolidaySyncSourceStatements[0]);
        if (!academicCalendarColumns.Contains("SourceYear"))
            academicCalendarHolidaySourceStatements.Add(AcademicCalendarHolidaySyncSourceStatements[1]);
        if (!academicCalendarColumns.Contains("IsOffDay"))
            academicCalendarHolidaySourceStatements.Add(AcademicCalendarHolidaySyncSourceStatements[2]);
        academicCalendarHolidaySourceStatements.Add(AcademicCalendarHolidaySyncSourceStatements[3]);
        await ApplyMigrationAsync(
            AcademicCalendarHolidaySyncSourceMigration,
            academicCalendarHolidaySourceStatements,
            cancellationToken);

        var evaluationSetupsExist = await db.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'EvaluationSetups'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            TeachingEvaluationMigration,
            evaluationSetupsExist ? [] : TeachingEvaluationStatements,
            cancellationToken);

        var teachingObservationEvaluationsExist = await db.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'TeachingObservationEvaluations'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            TeachingEvaluationClosedLoopMigration,
            teachingObservationEvaluationsExist ? [] : TeachingEvaluationClosedLoopStatements,
            cancellationToken);

        var makeupExamsExist = await db.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'MakeupExamPlans'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            MakeupExamsMigration,
            makeupExamsExist ? [] : MakeupExamStatements,
            cancellationToken);

        var makeupAutoJobsExist = await db.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'MakeupExamAutoJobs'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            MakeupExamAutoJobsMigration,
            makeupAutoJobsExist ? [] : MakeupExamAutoJobStatements,
            cancellationToken);

        var examArrangementJobsExist = await db.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'ExamArrangementJobs'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            ExamArrangementJobsMigration,
            examArrangementJobsExist ? [] : ExamArrangementJobStatements,
            cancellationToken);

        var exportJobsExist = await db.Database
            .SqlQueryRaw<int>("SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'ExamSignInExportJobs'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            ExamSignInExportJobsMigration,
            exportJobsExist ? [] : ExamSignInExportJobStatements,
            cancellationToken);

        var academicTermArchivingExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('AcademicTerms')
                WHERE name = 'IsArchived'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            AcademicTermArchivingMigration,
            academicTermArchivingExists ? [] : AcademicTermArchivingStatements,
            cancellationToken);

        var courseSelectionWaitlistExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('CourseEnrollments')
                WHERE name = 'WaitlistedAt'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            CourseSelectionWaitlistMigration,
            courseSelectionWaitlistExists ? [] : CourseSelectionWaitlistStatements,
            cancellationToken);

        var personalCalendarSubscriptionExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('AspNetUsers')
                WHERE name = 'CalendarSubscriptionStamp'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            PersonalCalendarSubscriptionMigration,
            personalCalendarSubscriptionExists
                ? []
                : PersonalCalendarSubscriptionStatements,
            cancellationToken);

        var officialDocumentsExist = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM sqlite_master
                WHERE type = 'table' AND name = 'OfficialDocuments'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            OfficialDocumentsMigration,
            officialDocumentsExist ? [] : OfficialDocumentStatements,
            cancellationToken);

        var messageDispatchesExist = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM sqlite_master
                WHERE type = 'table' AND name = 'MessageDispatches'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            UnifiedMessageCenterMigration,
            messageDispatchesExist ? [] : UnifiedMessageCenterStatements,
            cancellationToken);

        var classroomReservationsExist = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM sqlite_master
                WHERE type = 'table' AND name = 'ClassroomReservations'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            ClassroomReservationsMigration,
            classroomReservationsExist ? [] : ClassroomReservationStatements,
            cancellationToken);

        var backgroundJobOutboxExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM sqlite_master
                WHERE type = 'table' AND name = 'BackgroundJobOutboxMessages'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            BackgroundJobOutboxMigration,
            backgroundJobOutboxExists ? [] : BackgroundJobOutboxStatements,
            cancellationToken);

        var coursePrerequisitesExist = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM sqlite_master
                WHERE type = 'table' AND name = 'CoursePrerequisites'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            AcademicPlanningPrerequisitesMigration,
            coursePrerequisitesExist ? [] : AcademicPlanningPrerequisiteStatements,
            cancellationToken);

        var examRoomsExist = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM sqlite_master
                WHERE type = 'table' AND name = 'ExamRooms'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            ExamRoomMixingMigration,
            examRoomsExist ? [] : ExamRoomMixingStatements,
            cancellationToken);

        var examPublishJobsExist = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM sqlite_master
                WHERE type = 'table' AND name = 'ExamPublishJobs'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            ExamPublishJobsMigration,
            examPublishJobsExist ? [] : ExamPublishJobStatements,
            cancellationToken);
    }
}
