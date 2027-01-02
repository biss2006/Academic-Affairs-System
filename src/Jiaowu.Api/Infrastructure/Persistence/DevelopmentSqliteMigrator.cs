using Jiaowu.Api.Domain.Academic;
using Microsoft.EntityFrameworkCore;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class DevelopmentSqliteMigrator(
    AppDbContext db,
    ILogger<DevelopmentSqliteMigrator> logger)
{
    private const string PeopleAndCoursesMigration = "20260724_01_people_courses";
    private const string CurriculumPlansMigration = "20260724_02_curriculum_plans";
    private const string TeachingTasksMigration = "20260724_03_teaching_tasks";
    private const string SchedulesMigration = "20260724_04_schedules";
    private const string ClassCounselorMigration = "20260724_05_class_counselor";
    private const string CourseSelectionMigration = "20260724_06_course_selection";
    private const string GradesMigration = "20260724_07_grades";
    private const string ExamsMigration = "20260724_08_exams";
    private const string AttendanceMigration = "20260724_08b_attendance";
    private const string AttendancePeriodCountMigration = "20261114_attendance_period_count";
    private const string ExamEligibilityDecisionMigration = "20261114_exam_eligibility_decision";
    private const string StudentStatusChangesMigration = "20260724_09_student_status_changes";
    private const string StudentStatusChangeHistoryMigration = "20261107_student_status_change_history";
    private const string StudentStatusCourseEffectsMigration = "20261108_student_status_course_effects";
    private const string StudentStatusClassTransitionMigration = "20261108_student_status_class_transition";
    private const string StudentStatusServiceDatesMigration = "20261108_student_status_service_dates";
    private const string StudentStatusReceivingCollegeMigration = "20261108_student_status_receiving_college";
    private const string StudentStatusInitiatorMigration = "20261108_student_status_initiator";
    private const string StudentStatusGradeArchiveMigration = "20261108_student_status_grade_archive";
    private const string StudentMilitaryDischargeMigration = "20261108_student_military_discharge";
    private const string StudentStatusExperimentEffectMigration = "20261111_student_status_experiment_effect";
    private const string StudentStatusExperimentAuditMigration = "20261111_student_status_experiment_audit";
    private const string GraduationAuditsMigration = "20260724_10_graduation_audits";
    private const string DegreeAwardsMigration = "20260724_11_degree_awards";
    private const string GraduationClearanceMigration = "20260724_12_graduation_clearance";
    private const string CourseCategoriesMigration = "20260724_13_course_categories";
    private const string SchedulingOptimizationMigration =
        "20260724_14_scheduling_optimization";
    private const string TeacherCourseApplicationsMigration =
        "20260724_15_teacher_course_applications";
     private const string AutomaticScheduleJobsMigration =
         "20260724_16_automatic_schedule_jobs";
    private const string TeachingTaskSchedulingModesMigration =
        "20260725_17_teaching_task_scheduling_modes";
    private const string SchedulePublishJobsMigration =
        "20260725_18_schedule_publish_jobs";
    private const string FlexibleGradesMigration =
        "20260725_19_flexible_grades";
    private const string ExamSchedulingOptimizationMigration =
        "20260725_20_exam_scheduling_optimization";
    private const string RetakeEnrollmentMigration =
        "20260725_21_retake_enrollment";
    private const string CourseAdjustmentsMigration =
        "20260725_22_course_adjustments";
    private const string AttendanceAppealMigration =
        "20260725_23_attendance_appeal";
    private const string AttendanceCheckInMigration =
        "20260726_26_attendance_check_in";
    private const string ApprovalTablesMigration =
        "20260725_24_approval_tables";
    private const string ApprovalRouteSettingsMigration = "20261107_approval_route_settings";
    private const string AcademicWarningsMigration =
        "20260725_25_academic_warnings";
    private const string AcademicRiskDispositionWorkflowMigration =
        "20260818_academic_risk_disposition_workflow";
    private const string AcademicCalendarEventsMigration =
        "20260818_academic_calendar_events";
    private const string AcademicCalendarHolidaySyncSourceMigration =
        "20260818_academic_calendar_holiday_sync_source";
    private const string AcademicTermArchivingMigration =
        "20260726_27_academic_term_archiving";
    private const string CourseSelectionWaitlistMigration =
        "20260726_28_course_selection_waitlist";
    private const string PersonalCalendarSubscriptionMigration =
        "20260726_29_personal_calendar_subscription";
    private const string OfficialDocumentsMigration =
        "20260726_30_official_documents";
    private const string UnifiedMessageCenterMigration =
        "20260726_31_unified_message_center";
    private const string ClassroomReservationsMigration =
        "20260726_32_classroom_reservations";
    private const string BackgroundJobOutboxMigration =
        "20260726_33_background_job_outbox";
    private const string CourseAdjustmentOccurrencesMigration =
        "20260727_34_course_adjustment_occurrences";
    private const string AcademicPlanningPrerequisitesMigration =
        "20260727_35_academic_planning_prerequisites";
    private const string ExamRoomMixingMigration =
        "20260727_36_exam_room_mixing";
    private const string AttendanceCheckInAuditMigration =
        "20260728_37_attendance_check_in_audit";
    private const string ExamPublishJobsMigration =
        "20260728_38_exam_publish_jobs";
    private const string ExperimentManagementMigration =
        "20260728_39_experiment_management";
    private const string ExperimentGradeManagementMigration =
        "20260728_40_experiment_grade_management";
    private const string AppUpdateReleasesMigration =
        "20260729_41_app_update_releases";
    private const string IntegratedExperimentSchedulingMigration =
        "20260802_42_integrated_experiment_scheduling";
    private const string RefreshSessionsMigration =
        "20260803_43_refresh_sessions";
    private const string StudentPersonalProfileMigration =
        "20260803_44_student_personal_profile";
    private const string OtherExamResultsMigration =
        "20260808_45_other_exam_results";
    private const string CourseGradeStatisticsMigration =
        "20260808_46_course_grade_statistics";
    private const string CourseGradeDistributionMigration =
        "20260809_47_course_grade_distribution";
    private const string TeachingTaskGradeAnalyticsMigration =
        "20260809_48_teaching_task_grade_analytics";
    private const string SwaggerDocumentationSettingMigration =
        "20260809_49_swagger_documentation_setting";
    private const string ExperimentClassroomConstraintsMigration =
        "20260809_50_experiment_classroom_constraints";
    private const string SeparateExperimentClassroomScopeMigration =
        "20260809_51_separate_experiment_classroom_scope";
    private const string ReusableCourseGroupsMigration =
        "20260809_52_reusable_course_groups";
    private const string CourseGradeStatisticsRefreshSettingsMigration =
        "20260809_53_course_grade_statistics_refresh_settings";
    private const string ExperimentCourseGradesMigration =
        "20260809_54_experiment_course_grades";
    private const string NotificationInboxIndexesMigration =
        "20260810_55_notification_inbox_indexes";
    private const string SelfScheduledExperimentSelectionMigration =
        "20260811_56_self_scheduled_experiment_selection";
    private const string RetakeOnlyCourseSelectionScopeMigration =
        "20260815_57_retake_only_course_selection_scope";
    private const string StudentAcademicStatisticsMigration =
        "20260815_58_student_academic_statistics";
    private const string ScheduleOptimizationSettingsMigration =
        "20260817_59_schedule_optimization_settings";
    private const string ScheduleGeneticPreferencesMigration =
        "20260817_60_schedule_genetic_preferences";
    private const string ScheduleGeneticSearchSettingsMigration =
        "20260817_61_schedule_genetic_search_settings";
    private const string AutomaticScheduleGeneticProgressMigration =
        "20260817_62_automatic_schedule_genetic_progress";
    private const string ClassroomFloorAccessibilityMigration =
        "20260817_63_classroom_floor_accessibility";
    private const string CourseEquivalencyRulesAndWaitlistAuditMigration =
        "20260818_64_course_equivalency_rules_and_waitlist_audit";
    private const string VenueDisplayAnnouncementsMigration =
        "20260819_65_venue_display_announcements";
    private const string GradeAnalyticsCommentsMigration =
        "20260822_66_grade_analytics_comments";
    private const string CampusRegistrationPaymentsMigration =
        "20260822_67_campus_registration_payments";
    private const string CampusWalletBalancesMigration =
        "20260822_68_campus_wallet_balances";
    private const string TuitionBillingMigration = "20260822_69_tuition_billing";
    private const string PhysicalFitnessMigration = "20260929_70_physical_fitness";
    private const string UnifiedPluginPlatformMigration =
        "20261001_71_unified_plugin_platform";
    private const string PluginPackagesAndSdkMigration =
        "20261001_72_plugin_packages_and_sdk";
    private const string CourseGradeEvaluationMethodsMigration =
        "20261014_73_course_grade_evaluation_methods";
    private const string UserNavigationPreferencesMigration =
        "20261020_74_user_navigation_preferences";
    private const string ExamSignInExportFiltersMigration =
        "20261026_75_exam_sign_in_export_filters";
    private const string GradeAppealsMigration =
        "20261029_76_grade_appeals";
    private const string TeachingMonitoringWorkflowMigration =
        "20261029_77_teaching_monitoring_workflow";
    private const string MultiChannelNotificationsMigration =
        "20261029_78_multi_channel_notifications";
    private const string ImportDataQualityCenterMigration =
        "20261029_79_import_data_quality_center";
    private const string PasskeyCeremonyStatesMigration =
        "20261029_80_passkey_ceremony_states";

    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        if (!db.Database.IsSqlite())
        {
            return;
        }

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "__DevelopmentSchemaHistory" (
                "MigrationId" TEXT NOT NULL CONSTRAINT "PK___DevelopmentSchemaHistory" PRIMARY KEY,
                "AppliedAt" TEXT NOT NULL
            );
            """,
            cancellationToken);

        // Preserve the upgrade order for databases created by earlier versions.
        await UpgradeStudentRecordsAndGraduationAsync(cancellationToken);
        await UpgradeTeachingAndAttendanceAsync(cancellationToken);
        await UpgradeAcademicWorkflowsAsync(cancellationToken);
        await UpgradeExperimentsAndStatisticsAsync(cancellationToken);
        await UpgradeSchedulingAndCampusServicesAsync(cancellationToken);
        await UpgradeThesesAndPortalAsync(cancellationToken);
        await ApplyMigrationAsync("20270102_TeachingIssueNotes", [
            """
            CREATE TABLE IF NOT EXISTS "TeachingIssueNotes" (
                "Id" TEXT NOT NULL PRIMARY KEY,
                "TeachingTaskId" TEXT NOT NULL REFERENCES "TeachingTasks" ("Id") ON DELETE RESTRICT,
                "Kind" TEXT NOT NULL, "OperatorId" TEXT NOT NULL, "Content" TEXT NOT NULL,
                "CreatedAt" TEXT NOT NULL, "UpdatedAt" TEXT NOT NULL
            );
            """,
            """
            CREATE INDEX IF NOT EXISTS "IX_TeachingIssueNotes_TeachingTaskId_Kind_CreatedAt"
                ON "TeachingIssueNotes" ("TeachingTaskId", "Kind", "CreatedAt");
            """
        ], cancellationToken);
    }

    private async Task ApplyMigrationAsync(
        string migrationId,
        IEnumerable<string> statements,
        CancellationToken cancellationToken)
    {
        var applied = await db.Database
            .SqlQuery<string>(
                $"""
                 SELECT "MigrationId" AS "Value"
                 FROM "__DevelopmentSchemaHistory"
                 WHERE "MigrationId" = {migrationId}
                 """)
            .AnyAsync(cancellationToken);
        if (applied)
        {
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        foreach (var statement in statements)
        {
            await db.Database.ExecuteSqlRawAsync(statement, cancellationToken);
        }

        await db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO "__DevelopmentSchemaHistory" ("MigrationId", "AppliedAt")
             VALUES ({migrationId}, {DateTime.UtcNow});
             """,
            cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation(
            "Applied SQLite development schema migration {MigrationId}.",
            migrationId);
    }
}
