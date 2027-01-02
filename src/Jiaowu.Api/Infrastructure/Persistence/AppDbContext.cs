using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Common;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser, ApplicationRole, Guid>(options)
{
    public DbSet<BusinessSetting> BusinessSettings => Set<BusinessSetting>();
    public DbSet<FilePreviewSetting> FilePreviewSettings => Set<FilePreviewSetting>();
    public DbSet<NotificationSystemSetting> NotificationSystemSettings => Set<NotificationSystemSetting>();
    public DbSet<UserNavigationPreference> UserNavigationPreferences =>
        Set<UserNavigationPreference>();
    public DbSet<Campus> Campuses => Set<Campus>();
    public DbSet<ApprovalRouteSetting> ApprovalRouteSettings => Set<ApprovalRouteSetting>();
    public DbSet<ApprovalReviewEvent> ApprovalReviewEvents => Set<ApprovalReviewEvent>();
    public DbSet<ApprovalAttachmentPolicy> ApprovalAttachmentPolicies => Set<ApprovalAttachmentPolicy>();
    public DbSet<ApprovalArchiveSetting> ApprovalArchiveSettings => Set<ApprovalArchiveSetting>();
    public DbSet<ApprovalApplicationWindow> ApprovalApplicationWindows => Set<ApprovalApplicationWindow>();
    public DbSet<ApprovalAttachment> ApprovalAttachments => Set<ApprovalAttachment>();
    public DbSet<ApprovalAttachmentStorageSetting> ApprovalAttachmentStorageSettings => Set<ApprovalAttachmentStorageSetting>();
    public DbSet<College> Colleges => Set<College>();
    public DbSet<Major> Majors => Set<Major>();
    public DbSet<AdministrativeClass> AdministrativeClasses => Set<AdministrativeClass>();
    public DbSet<Building> Buildings => Set<Building>();
    public DbSet<Classroom> Classrooms => Set<Classroom>();
    public DbSet<ClassroomEquipment> ClassroomEquipment => Set<ClassroomEquipment>();
    public DbSet<ClassroomRepairTicket> ClassroomRepairTickets => Set<ClassroomRepairTicket>();
    public DbSet<PortalAnnouncement> PortalAnnouncements => Set<PortalAnnouncement>();
    public DbSet<VenueDisplayAnnouncement> VenueDisplayAnnouncements => Set<VenueDisplayAnnouncement>();
    public DbSet<AcademicTerm> AcademicTerms => Set<AcademicTerm>();
    public DbSet<AcademicCalendarEvent> AcademicCalendarEvents => Set<AcademicCalendarEvent>();
    public DbSet<Teacher> Teachers => Set<Teacher>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<StudentIdentityChange> StudentIdentityChanges => Set<StudentIdentityChange>();
    public DbSet<StudentDiscipline> StudentDisciplines => Set<StudentDiscipline>();
    public DbSet<StudentDisciplineType> StudentDisciplineTypes => Set<StudentDisciplineType>();
    public DbSet<StudentDisciplineEvent> StudentDisciplineEvents => Set<StudentDisciplineEvent>();
    public DbSet<CourseCategory> CourseCategories => Set<CourseCategory>();
    public DbSet<Course> Courses => Set<Course>();
    public DbSet<CoursePrerequisite> CoursePrerequisites => Set<CoursePrerequisite>();
    public DbSet<CurriculumPlan> CurriculumPlans => Set<CurriculumPlan>();
    public DbSet<CurriculumModule> CurriculumModules => Set<CurriculumModule>();
    public DbSet<CurriculumCourse> CurriculumCourses => Set<CurriculumCourse>();
    public DbSet<CourseGroup> CourseGroups => Set<CourseGroup>();
    public DbSet<CourseGroupCourse> CourseGroupCourses => Set<CourseGroupCourse>();
    public DbSet<TeachingTask> TeachingTasks => Set<TeachingTask>();
    public DbSet<MoodleCategoryMapping> MoodleCategoryMappings => Set<MoodleCategoryMapping>();
    public DbSet<TeachingTaskTeacher> TeachingTaskTeachers => Set<TeachingTaskTeacher>();
    public DbSet<TeachingTaskClass> TeachingTaskClasses => Set<TeachingTaskClass>();
    public DbSet<TeacherCourseApplication> TeacherCourseApplications =>
        Set<TeacherCourseApplication>();
    public DbSet<SchedulePlan> SchedulePlans => Set<SchedulePlan>();
    public DbSet<ScheduleEntry> ScheduleEntries => Set<ScheduleEntry>();
    public DbSet<PublishedScheduleOccurrence> PublishedScheduleOccurrences => Set<PublishedScheduleOccurrence>();
    public DbSet<ScheduleTimeSlot> ScheduleTimeSlots => Set<ScheduleTimeSlot>();
    public DbSet<ScheduleOptimizationSettings> ScheduleOptimizationSettings =>
        Set<ScheduleOptimizationSettings>();
    public DbSet<TeachingTaskScheduleConstraint> TeachingTaskScheduleConstraints =>
        Set<TeachingTaskScheduleConstraint>();
    public DbSet<TeachingTaskAllowedClassroom> TeachingTaskAllowedClassrooms =>
        Set<TeachingTaskAllowedClassroom>();
    public DbSet<TeachingTaskAllowedExperimentClassroom> TeachingTaskAllowedExperimentClassrooms =>
        Set<TeachingTaskAllowedExperimentClassroom>();
    public DbSet<AutomaticScheduleJob> AutomaticScheduleJobs =>
        Set<AutomaticScheduleJob>();
    public DbSet<SchedulePublishJob> SchedulePublishJobs =>
        Set<SchedulePublishJob>();
    public DbSet<ClassroomReservation> ClassroomReservations =>
        Set<ClassroomReservation>();
    public DbSet<CampusRegistrationProject> CampusRegistrationProjects =>
        Set<CampusRegistrationProject>();
    public DbSet<CampusRegistrationApplication> CampusRegistrationApplications =>
        Set<CampusRegistrationApplication>();
    public DbSet<CampusPaymentOrder> CampusPaymentOrders => Set<CampusPaymentOrder>();
    public DbSet<CampusWalletAccount> CampusWalletAccounts => Set<CampusWalletAccount>();
    public DbSet<CampusWalletTransaction> CampusWalletTransactions => Set<CampusWalletTransaction>();
    public DbSet<TuitionTermSetting> TuitionTermSettings => Set<TuitionTermSetting>();
    public DbSet<TuitionBill> TuitionBills => Set<TuitionBill>();
    public DbSet<TuitionCreditSnapshot> TuitionCreditSnapshots => Set<TuitionCreditSnapshot>();
    public DbSet<TuitionPayment> TuitionPayments => Set<TuitionPayment>();
    public DbSet<FeeCatalogItem> FeeCatalogItems => Set<FeeCatalogItem>();
    public DbSet<FeeCatalogPayment> FeeCatalogPayments => Set<FeeCatalogPayment>();
    public DbSet<ExperimentProject> ExperimentProjects => Set<ExperimentProject>();
    public DbSet<ExperimentSession> ExperimentSessions => Set<ExperimentSession>();
    public DbSet<ExperimentSessionInstructor> ExperimentSessionInstructors =>
        Set<ExperimentSessionInstructor>();
    public DbSet<ExperimentBooking> ExperimentBookings => Set<ExperimentBooking>();
    public DbSet<ExperimentGradeSheet> ExperimentGradeSheets =>
        Set<ExperimentGradeSheet>();
    public DbSet<ExperimentGradeItem> ExperimentGradeItems =>
        Set<ExperimentGradeItem>();
    public DbSet<ExperimentGradeRecord> ExperimentGradeRecords =>
        Set<ExperimentGradeRecord>();
    public DbSet<ExperimentCourseGrade> ExperimentCourseGrades =>
        Set<ExperimentCourseGrade>();
    public DbSet<ExperimentGradeItemScore> ExperimentGradeItemScores =>
        Set<ExperimentGradeItemScore>();
    public DbSet<CourseSelectionRound> CourseSelectionRounds =>
        Set<CourseSelectionRound>();
    public DbSet<CourseSelectionRoundGrade> CourseSelectionRoundGrades =>
        Set<CourseSelectionRoundGrade>();
    public DbSet<CourseSelectionOffering> CourseSelectionOfferings =>
        Set<CourseSelectionOffering>();
    public DbSet<CourseEnrollment> CourseEnrollments => Set<CourseEnrollment>();
    public DbSet<GradeSheet> GradeSheets => Set<GradeSheet>();
    public DbSet<GradeRecord> GradeRecords => Set<GradeRecord>();
    public DbSet<GradeItem> GradeItems => Set<GradeItem>();
    public DbSet<GradeItemScore> GradeItemScores => Set<GradeItemScore>();
    public DbSet<GradeScoreSubmission> GradeScoreSubmissions =>
        Set<GradeScoreSubmission>();
    public DbSet<GradeSubmissionBatch> GradeSubmissionBatches =>
        Set<GradeSubmissionBatch>();
    public DbSet<GradeSubmissionBatchRecord> GradeSubmissionBatchRecords =>
        Set<GradeSubmissionBatchRecord>();
    public DbSet<CourseGradeStatistic> CourseGradeStatistics =>
        Set<CourseGradeStatistic>();
    public DbSet<TeachingTaskGradeStatistic> TeachingTaskGradeStatistics =>
        Set<TeachingTaskGradeStatistic>();
    public DbSet<TeachingTaskGradeScoreBand> TeachingTaskGradeScoreBands =>
        Set<TeachingTaskGradeScoreBand>();
    public DbSet<CourseGradeStatisticsRefreshJob> CourseGradeStatisticsRefreshJobs =>
        Set<CourseGradeStatisticsRefreshJob>();
    public DbSet<GradeAnalyticsComment> GradeAnalyticsComments =>
        Set<GradeAnalyticsComment>();
    public DbSet<GradeAnalyticsCommentReaction> GradeAnalyticsCommentReactions =>
        Set<GradeAnalyticsCommentReaction>();
    public DbSet<StudentAcademicStatistic> StudentAcademicStatistics =>
        Set<StudentAcademicStatistic>();
    public DbSet<StudentAcademicTermStatistic> StudentAcademicTermStatistics =>
        Set<StudentAcademicTermStatistic>();
    public DbSet<OtherExamBatch> OtherExamBatches => Set<OtherExamBatch>();
    public DbSet<OtherExamResult> OtherExamResults => Set<OtherExamResult>();
    public DbSet<PhysicalTestBatch> PhysicalTestBatches => Set<PhysicalTestBatch>();
    public DbSet<PhysicalTestRecord> PhysicalTestRecords => Set<PhysicalTestRecord>();
    public DbSet<PhysicalTestItemResult> PhysicalTestItemResults => Set<PhysicalTestItemResult>();
    public DbSet<DormitoryBuilding> DormitoryBuildings => Set<DormitoryBuilding>();
    public DbSet<DormitoryRoom> DormitoryRooms => Set<DormitoryRoom>();
    public DbSet<DormitoryBed> DormitoryBeds => Set<DormitoryBed>();
    public DbSet<DormitoryOccupancy> DormitoryOccupancies => Set<DormitoryOccupancy>();
    public DbSet<DormitoryAllocationBatch> DormitoryAllocationBatches => Set<DormitoryAllocationBatch>();
    public DbSet<DormitoryStayHistory> DormitoryStayHistories => Set<DormitoryStayHistory>();
    public DbSet<DormitoryApplication> DormitoryApplications => Set<DormitoryApplication>();
    public DbSet<DormitoryHygieneBatch> DormitoryHygieneBatches => Set<DormitoryHygieneBatch>();
    public DbSet<DormitoryHygieneScore> DormitoryHygieneScores => Set<DormitoryHygieneScore>();
    public DbSet<DormitoryHygieneCalculation> DormitoryHygieneCalculations => Set<DormitoryHygieneCalculation>();
    public DbSet<DormitoryHygieneCalculationBatch> DormitoryHygieneCalculationBatches => Set<DormitoryHygieneCalculationBatch>();
    public DbSet<DormitoryHygieneStudentSummary> DormitoryHygieneStudentSummaries => Set<DormitoryHygieneStudentSummary>();
    public DbSet<ComprehensiveAssessmentScheme> ComprehensiveAssessmentSchemes => Set<ComprehensiveAssessmentScheme>();
    public DbSet<ComprehensiveAssessmentDimension> ComprehensiveAssessmentDimensions => Set<ComprehensiveAssessmentDimension>();
    public DbSet<ComprehensiveAssessmentRule> ComprehensiveAssessmentRules => Set<ComprehensiveAssessmentRule>();
    public DbSet<ComprehensiveAssessmentBatch> ComprehensiveAssessmentBatches => Set<ComprehensiveAssessmentBatch>();
    public DbSet<ComprehensiveAssessmentScheduleNode> ComprehensiveAssessmentScheduleNodes => Set<ComprehensiveAssessmentScheduleNode>();
    public DbSet<ComprehensiveAssessmentDimensionLock> ComprehensiveAssessmentDimensionLocks => Set<ComprehensiveAssessmentDimensionLock>();
    public DbSet<ComprehensiveAssessmentDimensionSnapshot> ComprehensiveAssessmentDimensionSnapshots => Set<ComprehensiveAssessmentDimensionSnapshot>();
    public DbSet<ComprehensiveAssessmentLiveResult> ComprehensiveAssessmentLiveResults => Set<ComprehensiveAssessmentLiveResult>();
    public DbSet<ComprehensiveAssessmentLiveResultDetail> ComprehensiveAssessmentLiveResultDetails => Set<ComprehensiveAssessmentLiveResultDetail>();
    public DbSet<ComprehensiveAssessmentDeclaration> ComprehensiveAssessmentDeclarations => Set<ComprehensiveAssessmentDeclaration>();
    public DbSet<ComprehensiveAssessmentResult> ComprehensiveAssessmentResults => Set<ComprehensiveAssessmentResult>();
    public DbSet<ComprehensiveAssessmentResultDetail> ComprehensiveAssessmentResultDetails => Set<ComprehensiveAssessmentResultDetail>();
    public DbSet<ComprehensiveAssessmentAppeal> ComprehensiveAssessmentAppeals => Set<ComprehensiveAssessmentAppeal>();
    public DbSet<ComprehensiveAssessmentPublication> ComprehensiveAssessmentPublications => Set<ComprehensiveAssessmentPublication>();
    public DbSet<AttendanceSheet> AttendanceSheets => Set<AttendanceSheet>();
    public DbSet<ExamEligibilityDecision> ExamEligibilityDecisions => Set<ExamEligibilityDecision>();
    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
    public DbSet<AttendanceCheckInAttempt> AttendanceCheckInAttempts =>
        Set<AttendanceCheckInAttempt>();
    public DbSet<ExamPlan> ExamPlans => Set<ExamPlan>();
    public DbSet<ExamArrangementJob> ExamArrangementJobs =>
        Set<ExamArrangementJob>();
    public DbSet<ExamSignInExportJob> ExamSignInExportJobs =>
        Set<ExamSignInExportJob>();
    public DbSet<ExamPublishJob> ExamPublishJobs =>
        Set<ExamPublishJob>();
    public DbSet<ExamSession> ExamSessions => Set<ExamSession>();
    public DbSet<ExamSessionInvigilator> ExamSessionInvigilators =>
        Set<ExamSessionInvigilator>();
    public DbSet<ExamRoomAssignment> ExamRooms => Set<ExamRoomAssignment>();
    public DbSet<ExamRoomSession> ExamRoomSessions => Set<ExamRoomSession>();
    public DbSet<ExamSeatAssignment> ExamSeats => Set<ExamSeatAssignment>();
    public DbSet<ExamRoomInvigilator> ExamRoomInvigilators =>
        Set<ExamRoomInvigilator>();
    public DbSet<MakeupExamPlan> MakeupExamPlans => Set<MakeupExamPlan>();
    public DbSet<MakeupExamSession> MakeupExamSessions => Set<MakeupExamSession>();
    public DbSet<MakeupExamSessionInvigilator> MakeupExamSessionInvigilators =>
        Set<MakeupExamSessionInvigilator>();
    public DbSet<MakeupExamEnrollment> MakeupExamEnrollments =>
        Set<MakeupExamEnrollment>();
    public DbSet<MakeupExamAutoJob> MakeupExamAutoJobs => Set<MakeupExamAutoJob>();
    public DbSet<CourseAdjustment> CourseAdjustments => Set<CourseAdjustment>();
    public DbSet<CourseExemption> CourseExemptions => Set<CourseExemption>();
    public DbSet<DeferredExam> DeferredExams => Set<DeferredExam>();
    public DbSet<GradeModification> GradeModifications => Set<GradeModification>();
    public DbSet<CourseSubstitution> CourseSubstitutions => Set<CourseSubstitution>();
    public DbSet<StudentLeave> StudentLeaves => Set<StudentLeave>();
    public DbSet<GradeAppeal> GradeAppeals => Set<GradeAppeal>();
    public DbSet<TeachingMonitoringSetting> TeachingMonitoringSettings =>
        Set<TeachingMonitoringSetting>();
    public DbSet<TeachingIssueNote> TeachingIssueNotes => Set<TeachingIssueNote>();
    public DbSet<TeachingMonitoringReminder> TeachingMonitoringReminders =>
        Set<TeachingMonitoringReminder>();
    public DbSet<CourseEquivalencyRule> CourseEquivalencyRules => Set<CourseEquivalencyRule>();
    public DbSet<WarningRule> WarningRules => Set<WarningRule>();
    public DbSet<WarningRecord> WarningRecords => Set<WarningRecord>();
    public DbSet<AcademicRiskCase> AcademicRiskCases => Set<AcademicRiskCase>();
    public DbSet<AcademicRiskCaseEntry> AcademicRiskCaseEntries => Set<AcademicRiskCaseEntry>();
    public DbSet<EvaluationSetup> EvaluationSetups => Set<EvaluationSetup>();
    public DbSet<EvaluationDimension> EvaluationDimensions => Set<EvaluationDimension>();
    public DbSet<EvaluationRecord> EvaluationRecords => Set<EvaluationRecord>();
    public DbSet<EvaluationScore> EvaluationScores => Set<EvaluationScore>();
    public DbSet<TeachingObservationEvaluation> TeachingObservationEvaluations => Set<TeachingObservationEvaluation>();
    public DbSet<TeachingImprovementPlan> TeachingImprovementPlans => Set<TeachingImprovementPlan>();
    public DbSet<TeachingImprovementReview> TeachingImprovementReviews => Set<TeachingImprovementReview>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationPreference> NotificationPreferences =>
        Set<NotificationPreference>();
    public DbSet<WebPushSubscription> WebPushSubscriptions =>
        Set<WebPushSubscription>();
    public DbSet<NotificationDelivery> NotificationDeliveries =>
        Set<NotificationDelivery>();
    public DbSet<DataImportBatch> DataImportBatches => Set<DataImportBatch>();
    public DbSet<MessageDispatch> MessageDispatches => Set<MessageDispatch>();
    public DbSet<StudentStatusChange> StudentStatusChanges =>
        Set<StudentStatusChange>();
    public DbSet<StudentStatusChangeCourseEffect> StudentStatusChangeCourseEffects =>
        Set<StudentStatusChangeCourseEffect>();
    public DbSet<StudentStatusChangeGradeArchive> StudentStatusChangeGradeArchives =>
        Set<StudentStatusChangeGradeArchive>();
    public DbSet<StudentMilitaryDischargeReport> StudentMilitaryDischargeReports =>
        Set<StudentMilitaryDischargeReport>();
    public DbSet<StudentStatusChangeExperimentEffect> StudentStatusChangeExperimentEffects =>
        Set<StudentStatusChangeExperimentEffect>();
    public DbSet<StudentStatusChangeEvent> StudentStatusChangeEvents =>
        Set<StudentStatusChangeEvent>();
    public DbSet<GraduationAuditBatch> GraduationAuditBatches =>
        Set<GraduationAuditBatch>();
    public DbSet<GraduationRetakeGradeReminder> GraduationRetakeGradeReminders =>
        Set<GraduationRetakeGradeReminder>();
    public DbSet<GraduationAuditResult> GraduationAuditResults =>
        Set<GraduationAuditResult>();
    public DbSet<DegreeAwardBatch> DegreeAwardBatches => Set<DegreeAwardBatch>();
    public DbSet<DegreeAwardResult> DegreeAwardResults => Set<DegreeAwardResult>();
    public DbSet<GraduationClearanceBatch> GraduationClearanceBatches =>
        Set<GraduationClearanceBatch>();
    public DbSet<GraduationClearanceItem> GraduationClearanceItems =>
        Set<GraduationClearanceItem>();
    public DbSet<GraduationClearanceRecord> GraduationClearanceRecords =>
        Set<GraduationClearanceRecord>();
    public DbSet<OfficialDocument> OfficialDocuments => Set<OfficialDocument>();
    public DbSet<OfficialDocumentDownload> OfficialDocumentDownloads =>
        Set<OfficialDocumentDownload>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<BackgroundJobOutboxMessage> BackgroundJobOutboxMessages =>
        Set<BackgroundJobOutboxMessage>();
    public DbSet<AppUpdateRelease> AppUpdateReleases =>
        Set<AppUpdateRelease>();
    public DbSet<SystemFeatureSetting> SystemFeatureSettings =>
        Set<SystemFeatureSetting>();
    public DbSet<PluginInstallation> PluginInstallations =>
        Set<PluginInstallation>();
    public DbSet<PluginPackageRelease> PluginPackageReleases =>
        Set<PluginPackageRelease>();
    public DbSet<PluginMigrationHistory> PluginMigrationHistory =>
        Set<PluginMigrationHistory>();
    public DbSet<CourseGradeStatisticsRefreshSetting> CourseGradeStatisticsRefreshSettings =>
        Set<CourseGradeStatisticsRefreshSetting>();
    public DbSet<RefreshSession> RefreshSessions => Set<RefreshSession>();
    public DbSet<PasskeyCredential> PasskeyCredentials => Set<PasskeyCredential>();
    public DbSet<PasskeyCeremonyState> PasskeyCeremonyStates => Set<PasskeyCeremonyState>();

    protected override void ConfigureConventions(
        ModelConfigurationBuilder configurationBuilder)
    {
        base.ConfigureConventions(configurationBuilder);

        // Connector/NET returns MySQL DATE values as DateTime. An explicit
        // provider conversion prevents EF from asking the reader for DateOnly.
        configurationBuilder.Properties<DateOnly>()
            .HaveConversion<DateOnlyDateTimeConverter>()
            .HaveColumnType("date");

        // Connector/NET returns MySQL TIME values as TimeSpan. Convert at the
        // provider boundary so schedule time slots can still use TimeOnly.
        configurationBuilder.Properties<TimeOnly>()
            .HaveConversion<TimeOnlyTimeSpanConverter>()
            .HaveColumnType("time");

        // MySQL DATETIME has no offset or DateTimeKind. All system timestamps
        // are persisted as UTC, so restore that contract when materializing
        // them. System.Text.Json will then emit the trailing "Z", allowing
        // browsers to convert timestamps to the viewer's local time correctly.
        configurationBuilder.Properties<DateTime>()
            .HaveConversion<UtcDateTimeConverter>()
            .HaveColumnType("datetime(6)");
    }

    public DbSet<ArchiveEvent> ArchiveEvents => Set<ArchiveEvent>();
    public DbSet<GraduationThesisBatch> GraduationThesisBatches => Set<GraduationThesisBatch>();
    public DbSet<ThesisTopic> ThesisTopics => Set<ThesisTopic>();
    public DbSet<ThesisProcessRecord> ThesisProcessRecords => Set<ThesisProcessRecord>();
    public DbSet<ThesisSelectionApplication> ThesisSelectionApplications => Set<ThesisSelectionApplication>();
    public DbSet<GraduationThesisProject> GraduationThesisProjects => Set<GraduationThesisProject>();
    public DbSet<ThesisProposalSubmission> ThesisProposalSubmissions => Set<ThesisProposalSubmission>();
    public DbSet<ThesisAssignmentChange> ThesisAssignmentChanges => Set<ThesisAssignmentChange>();
    public DbSet<ThesisManuscript> ThesisManuscripts => Set<ThesisManuscript>();
    public DbSet<ThesisFinalSubmission> ThesisFinalSubmissions => Set<ThesisFinalSubmission>();
    public DbSet<ThesisDefensePanel> ThesisDefensePanels => Set<ThesisDefensePanel>();
    public DbSet<ThesisDefenseRound> ThesisDefenseRounds => Set<ThesisDefenseRound>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        ConfigureIdentityAndCatalog(builder);
        ConfigureCurriculumAndScheduling(builder);
        ConfigureExperimentsAndEnrollment(builder);
        ConfigureGradesAndAttendance(builder);
        ConfigureExaminations(builder);
        ConfigureStudentStatusAndGraduation(builder);
        ConfigureMonitoringAndStudentAffairs(builder);
        ConfigureCampusAndAcademicWorkflows(builder);
        ConfigureMessagingAndOperations(builder);
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        foreach (var entry in ChangeTracker.Entries<EntityBase>()
                     .Where(x => x.State == EntityState.Modified))
        {
            entry.Entity.UpdatedAt = DateTime.UtcNow;
        }

        return base.SaveChangesAsync(cancellationToken);
    }

    private static void ConfigureCatalog<TEntity>(ModelBuilder builder)
        where TEntity : CatalogEntity
    {
        builder.Entity<TEntity>(entity =>
        {
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.Name).HasMaxLength(100);
            entity.HasIndex(x => x.Code).IsUnique();
            entity.HasIndex(x => new { x.IsEnabled, x.SortOrder });
        });
    }
}

public sealed class DateOnlyDateTimeConverter()
    : ValueConverter<DateOnly, DateTime>(
        date => date.ToDateTime(TimeOnly.MinValue),
        value => DateOnly.FromDateTime(value));

public sealed class TimeOnlyTimeSpanConverter()
    : ValueConverter<TimeOnly, TimeSpan>(
        time => time.ToTimeSpan(),
        value => TimeOnly.FromTimeSpan(value));

public sealed class UtcDateTimeConverter()
    : ValueConverter<DateTime, DateTime>(
        value => value.Kind == DateTimeKind.Local
            ? value.ToUniversalTime()
            : DateTime.SpecifyKind(value, DateTimeKind.Utc),
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

public sealed class UnspecifiedDateTimeConverter()
    : ValueConverter<DateTime, DateTime>(
        value => DateTime.SpecifyKind(value, DateTimeKind.Unspecified),
        value => DateTime.SpecifyKind(value, DateTimeKind.Unspecified));
