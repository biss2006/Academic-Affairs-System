using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator
{
    private async Task UpgradeTeachingAndAttendanceAsync(CancellationToken cancellationToken)
    {
        var courseCategoryColumnExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('Courses')
                WHERE name = 'CourseCategoryId'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            CourseCategoriesMigration,
            courseCategoryColumnExists
                ? CourseCategoriesStatements.Where(
                    statement => !statement.StartsWith(
                        "ALTER TABLE", StringComparison.OrdinalIgnoreCase))
                : CourseCategoriesStatements,
            cancellationToken);
        var schedulingOptimizationExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM sqlite_master
                WHERE type = 'table' AND name = 'ScheduleTimeSlots'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            SchedulingOptimizationMigration,
            schedulingOptimizationExists ? [] : SchedulingOptimizationStatements,
            cancellationToken);
        var teacherCourseApplicationsExist = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM sqlite_master
                WHERE type = 'table' AND name = 'TeacherCourseApplications'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            TeacherCourseApplicationsMigration,
            teacherCourseApplicationsExist ? [] : TeacherCourseApplicationStatements,
            cancellationToken);
        var automaticScheduleJobsExist = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM sqlite_master
                WHERE type = 'table' AND name = 'AutomaticScheduleJobs'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
         await ApplyMigrationAsync(
             AutomaticScheduleJobsMigration,
             automaticScheduleJobsExist ? [] : AutomaticScheduleJobStatements,
             cancellationToken);
        var teachingTaskSchedulingModeExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('TeachingTasks')
                WHERE name = 'SchedulingMode'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            TeachingTaskSchedulingModesMigration,
            teachingTaskSchedulingModeExists ? [] : TeachingTaskSchedulingModeStatements,
            cancellationToken);
        var schedulePublishJobsExist = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM sqlite_master
                WHERE type = 'table' AND name = 'SchedulePublishJobs'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            SchedulePublishJobsMigration,
            schedulePublishJobsExist ? [] : SchedulePublishJobStatements,
            cancellationToken);

        var midtermWeightExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('GradeSheets')
                WHERE name = 'MidtermWeight'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            FlexibleGradesMigration,
            midtermWeightExists
                ? FlexibleGradesUpgradeStatements
                : FlexibleGradesNewStatements,
            cancellationToken);

        var attendanceSheetsExist = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM sqlite_master
                WHERE type = 'table' AND name = 'AttendanceSheets'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            AttendanceMigration,
            attendanceSheetsExist ? [] : AttendanceStatements,
            cancellationToken);

        var attendancePeriodCountExists = await db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS \"Value\" FROM pragma_table_info('AttendanceSheets') WHERE name = 'PeriodCount'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(AttendancePeriodCountMigration, attendancePeriodCountExists ? [] :
            ["ALTER TABLE \"AttendanceSheets\" ADD COLUMN \"PeriodCount\" INTEGER NOT NULL DEFAULT 1;"], cancellationToken);
        var examEligibilityDecisionExists = await db.Database.SqlQueryRaw<int>(
            "SELECT COUNT(*) AS \"Value\" FROM sqlite_master WHERE type = 'table' AND name = 'ExamEligibilityDecisions'")
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(ExamEligibilityDecisionMigration, examEligibilityDecisionExists ? [] :
            ["CREATE TABLE \"ExamEligibilityDecisions\" (\"TeachingTaskId\" TEXT NOT NULL, \"StudentId\" TEXT NOT NULL, \"Cancelled\" INTEGER NOT NULL, \"PreviousExamStatus\" INTEGER NULL, \"PreviousGradeResult\" INTEGER NULL, \"Comment\" TEXT NULL, \"ReviewedByUserId\" TEXT NOT NULL, \"ReviewedAt\" TEXT NOT NULL, PRIMARY KEY (\"TeachingTaskId\", \"StudentId\"), FOREIGN KEY (\"TeachingTaskId\") REFERENCES \"TeachingTasks\" (\"Id\") ON DELETE RESTRICT, FOREIGN KEY (\"StudentId\") REFERENCES \"Students\" (\"Id\") ON DELETE RESTRICT);"], cancellationToken);

        var examSchedulingOptimizationExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('ExamSessions')
                WHERE name = 'ExamDate'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            ExamSchedulingOptimizationMigration,
            examSchedulingOptimizationExists
                ? []
                : ExamSchedulingOptimizationStatements,
            cancellationToken);

        var retakeEnrollmentExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('CourseEnrollments')
                WHERE name = 'EnrollmentType'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            RetakeEnrollmentMigration,
            retakeEnrollmentExists ? [] : RetakeEnrollmentStatements,
            cancellationToken);

        var courseAdjustmentsExist = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM sqlite_master
                WHERE type = 'table' AND name = 'CourseAdjustments'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            CourseAdjustmentsMigration,
            courseAdjustmentsExist ? [] : CourseAdjustmentsStatements,
            cancellationToken);

        var courseAdjustmentOccurrencesExist = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('CourseAdjustments')
                WHERE name = 'SourceScheduleEntryId'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            CourseAdjustmentOccurrencesMigration,
            courseAdjustmentOccurrencesExist
                ? []
                : CourseAdjustmentOccurrencesStatements,
            cancellationToken);

        var attendanceAppealExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('AttendanceRecords')
                WHERE name = 'AppealStatus'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            AttendanceAppealMigration,
            attendanceAppealExists ? [] : AttendanceAppealStatements,
            cancellationToken);

        var attendanceCheckInExists = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM pragma_table_info('AttendanceSheets')
                WHERE name = 'CheckInMethod'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            AttendanceCheckInMigration,
            attendanceCheckInExists ? [] : AttendanceCheckInStatements,
            cancellationToken);
        var attendanceCheckInAttemptsExist = await db.Database
            .SqlQueryRaw<int>(
                """
                SELECT COUNT(*) AS "Value"
                FROM sqlite_master
                WHERE type = 'table' AND name = 'AttendanceCheckInAttempts'
                """)
            .AnyAsync(value => value > 0, cancellationToken);
        await ApplyMigrationAsync(
            AttendanceCheckInAuditMigration,
            attendanceCheckInAttemptsExist ? [] : AttendanceCheckInAuditStatements,
            cancellationToken);
    }
}
