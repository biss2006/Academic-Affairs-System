using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Common;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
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
        builder.Entity<ApprovalReviewEvent>().HasIndex(x => new { x.ReviewerUserId, x.ReviewedAt });
        builder.Entity<ApprovalReviewEvent>().HasIndex(x => new { x.Type, x.ApprovalId, x.SecondaryId });
        builder.Entity<ArchiveEvent>().HasIndex(x => new { x.Kind, x.EntityId, x.CreatedAt });
        builder.Entity<Teacher>().HasIndex(x => x.IsArchived);
        builder.Entity<Teacher>().Property(x => x.IsArchived).IsConcurrencyToken();
        builder.Entity<Student>().HasIndex(x => x.IsArchived);
        builder.Entity<Student>().Property(x => x.IsArchived).IsConcurrencyToken();
        builder.Entity<Student>().Property(x => x.Gender).IsConcurrencyToken();
        builder.Entity<Student>().Property(x => x.DateOfBirth).IsConcurrencyToken();
        builder.Entity<Student>().Property(x => x.IdCardNumber).IsConcurrencyToken();
        builder.Entity<Student>().Property(x => x.Nationality).IsConcurrencyToken();
        builder.Entity<Student>().Property(x => x.Ethnicity).IsConcurrencyToken();
        builder.Entity<Student>().Property(x => x.PoliticalStatus).IsConcurrencyToken();
        builder.Entity<Student>().Property(x => x.NativePlace).IsConcurrencyToken();
        builder.Entity<Student>().Property(x => x.SpecialTags).IsConcurrencyToken();
        builder.Entity<Student>().Property(x => x.SpecialNeeds).IsConcurrencyToken();
        builder.Entity<StudentIdentityChange>(entity =>
        {
            entity.Property(x => x.PendingSlot).HasMaxLength(16);
            entity.Property(x => x.Status).IsConcurrencyToken();
            entity.HasIndex(x => new { x.StudentId, x.PendingSlot }).IsUnique();
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<Course>().HasIndex(x => x.IsArchived);
        builder.Entity<Course>().Property(x => x.IsArchived).IsConcurrencyToken();
        builder.Entity<GradeSheet>().HasIndex(x => x.IsArchived);
        builder.Entity<GradeSheet>().Property(x => x.IsArchived).IsConcurrencyToken();
        builder.Entity<AcademicTerm>().HasIndex(x => x.IsArchived);
        builder.Entity<AcademicTerm>().Property(x => x.IsArchived).IsConcurrencyToken();


        builder.Entity<ApplicationUser>(entity =>
        {
            entity.Property(x => x.DisplayName).HasMaxLength(50);
            entity.Property(x => x.StaffNumber).HasMaxLength(30);
            entity.Property(x => x.CalendarSubscriptionStamp).HasMaxLength(64);
            entity.HasIndex(x => x.StaffNumber);
        });

        builder.Entity<UserNavigationPreference>(entity =>
        {
            entity.HasKey(x => x.UserId);
            entity.Property(x => x.ConfigurationJson).HasColumnType("text");
            entity.HasOne(x => x.User)
                .WithOne()
                .HasForeignKey<UserNavigationPreference>(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ApplicationRole>(entity =>
        {
            entity.Property(x => x.Description).HasMaxLength(100);
        });

        builder.Entity<RefreshSession>(entity =>
        {
            entity.Property(x => x.TokenHash).HasMaxLength(64);
            entity.Property(x => x.SecurityStamp).HasMaxLength(100);
            entity.Property(x => x.ClientType)
                .HasConversion<string>()
                .HasMaxLength(20);
            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.HasIndex(x => new { x.UserId, x.ExpiresAt });
            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<PasskeyCredential>(entity =>
        {
            entity.Property(x => x.CredentialId).HasMaxLength(2048);
            entity.Property(x => x.CredentialIdHash).HasMaxLength(64);
            entity.Property(x => x.FriendlyName).HasMaxLength(100);
            entity.Property(x => x.Transports).HasMaxLength(200);
            entity.HasIndex(x => x.CredentialIdHash).IsUnique();
            entity.HasIndex(x => x.UserId);
            entity.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<PasskeyCeremonyState>(entity =>
        {
            entity.Property(x => x.TokenHash).HasMaxLength(64);
            entity.Property(x => x.PayloadJson).HasColumnType("longtext");
            entity.HasIndex(x => x.TokenHash).IsUnique();
            entity.HasIndex(x => x.ExpiresAt);
        });

        ConfigureCatalog<Campus>(builder);
        ConfigureCatalog<College>(builder);
        ConfigureCatalog<Major>(builder);
        ConfigureCatalog<AdministrativeClass>(builder);
        ConfigureCatalog<Building>(builder);
        ConfigureCatalog<Classroom>(builder);
        ConfigureCatalog<AcademicTerm>(builder);
        ConfigureCatalog<CourseCategory>(builder);
        ConfigureCatalog<Course>(builder);

        builder.Entity<College>()
            .HasOne(x => x.Campus)
            .WithMany()
            .HasForeignKey(x => x.CampusId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Major>()
            .HasOne(x => x.College)
            .WithMany()
            .HasForeignKey(x => x.CollegeId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<AdministrativeClass>()
            .HasOne(x => x.Major)
            .WithMany()
            .HasForeignKey(x => x.MajorId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.Entity<AdministrativeClass>(entity =>
        {
            entity.HasIndex(x => x.CounselorUserId);
            entity.HasOne(x => x.CounselorUser)
                .WithMany()
                .HasForeignKey(x => x.CounselorUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<Building>()
            .HasOne(x => x.Campus)
            .WithMany()
            .HasForeignKey(x => x.CampusId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Classroom>(entity =>
        {
            entity.Property(x => x.Floor).HasDefaultValue(1);
            entity.Property(x => x.AvailabilityStatus)
                .HasDefaultValue(ClassroomAvailabilityStatus.Normal)
                .HasSentinel((ClassroomAvailabilityStatus)0);
            entity.HasOne(x => x.Building)
                .WithMany()
                .HasForeignKey(x => x.BuildingId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AcademicTerm>(entity =>
        {
            entity.HasIndex(x => x.IsCurrent);
            entity.HasIndex(x => x.IsArchived);
        });

        builder.Entity<Teacher>(entity =>
        {
            entity.Property(x => x.TeacherNumber).HasMaxLength(30);
            entity.Property(x => x.Name).HasMaxLength(50);
            entity.Property(x => x.Title).HasMaxLength(30);
            entity.Property(x => x.Phone).HasMaxLength(30);
            entity.Property(x => x.Email).HasMaxLength(100);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => x.TeacherNumber).IsUnique();
            entity.HasIndex(x => new { x.CollegeId, x.Status });
            entity.HasOne(x => x.College)
                .WithMany()
                .HasForeignKey(x => x.CollegeId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<Student>(entity =>
        {
            entity.Property(x => x.StudentNumber).HasMaxLength(30);
            entity.Property(x => x.Name).HasMaxLength(50);
            entity.Property(x => x.EnglishName).HasMaxLength(100);
            entity.Property(x => x.IdCardNumber).HasMaxLength(30);
            entity.Property(x => x.Nationality).HasMaxLength(50);
            entity.Property(x => x.Ethnicity).HasMaxLength(50);
            entity.Property(x => x.PoliticalStatus).HasMaxLength(50);
            entity.Property(x => x.NativePlace).HasMaxLength(100);
            entity.Property(x => x.HouseholdAddress).HasMaxLength(300);
            entity.Property(x => x.CurrentAddress).HasMaxLength(300);
            entity.Property(x => x.PostalCode).HasMaxLength(20);
            entity.Property(x => x.Phone).HasMaxLength(30);
            entity.Property(x => x.Email).HasMaxLength(100);
            entity.Property(x => x.Qq).HasMaxLength(30);
            entity.Property(x => x.WeChat).HasMaxLength(60);
            entity.Property(x => x.EmergencyContactName).HasMaxLength(50);
            entity.Property(x => x.EmergencyContactRelationship).HasMaxLength(30);
            entity.Property(x => x.EmergencyContactPhone).HasMaxLength(30);
            entity.Property(x => x.SpecialTags).HasMaxLength(300);
            entity.Property(x => x.SpecialNeeds).HasMaxLength(1000);
            entity.Property(x => x.Biography).HasMaxLength(1000);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => x.StudentNumber).IsUnique();
            entity.HasIndex(x => new { x.AdministrativeClassId, x.Status });
            entity.HasIndex(x => x.EnrollmentYear);
            entity.HasOne(x => x.AdministrativeClass)
                .WithMany(x => x.Students)
                .HasForeignKey(x => x.AdministrativeClassId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<Course>(entity =>
        {
            entity.Property(x => x.EnglishName).HasMaxLength(150);
            entity.Property(x => x.Credits).HasPrecision(5, 2);
            entity.Property(x => x.Description).HasMaxLength(1000);
            entity.Property(x => x.GradeEvaluationMethod)
                .HasDefaultValue(GradeEvaluationMethod.Percentage)
                .HasSentinel((GradeEvaluationMethod)0);
            entity.HasIndex(x => new { x.CollegeId, x.Nature });
            entity.HasIndex(x => x.CourseCategoryId);
            entity.HasOne(x => x.College)
                .WithMany()
                .HasForeignKey(x => x.CollegeId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.CourseCategory)
                .WithMany()
                .HasForeignKey(x => x.CourseCategoryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CoursePrerequisite>(entity =>
        {
            entity.HasIndex(x => new { x.CourseId, x.PrerequisiteCourseId })
                .IsUnique();
            entity.HasOne(x => x.Course)
                .WithMany(x => x.Prerequisites)
                .HasForeignKey(x => x.CourseId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.PrerequisiteCourse)
                .WithMany(x => x.RequiredByCourses)
                .HasForeignKey(x => x.PrerequisiteCourseId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CurriculumPlan>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120);
            entity.Property(x => x.Version).HasMaxLength(30);
            entity.Property(x => x.TotalCredits).HasPrecision(6, 2);
            entity.Property(x => x.Description).HasMaxLength(1000);
            entity.HasIndex(x => new { x.MajorId, x.EffectiveGrade, x.Version }).IsUnique();
            entity.HasIndex(x => new { x.Status, x.EffectiveGrade });
            entity.HasOne(x => x.Major)
                .WithMany()
                .HasForeignKey(x => x.MajorId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CurriculumModule>(entity =>
        {
            entity.Property(x => x.Code).HasMaxLength(30);
            entity.Property(x => x.Name).HasMaxLength(100);
            entity.Property(x => x.RequiredCredits).HasPrecision(6, 2);
            entity.HasIndex(x => new { x.CurriculumPlanId, x.Code }).IsUnique();
            entity.HasOne(x => x.CurriculumPlan)
                .WithMany(x => x.Modules)
                .HasForeignKey(x => x.CurriculumPlanId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<CurriculumCourse>(entity =>
        {
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new { x.CurriculumModuleId, x.CourseId }).IsUnique();
            entity.HasOne(x => x.CurriculumModule)
                .WithMany(x => x.Courses)
                .HasForeignKey(x => x.CurriculumModuleId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Course)
                .WithMany()
                .HasForeignKey(x => x.CourseId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TeachingTask>(entity =>
        {
            entity.Property(x => x.TaskNumber).HasMaxLength(40);
            entity.Property(x => x.MoodleCourseUrl).HasMaxLength(2048);
            entity.Property(x => x.Name).HasMaxLength(120);
            entity.Property(x => x.GenerationBatchCode).HasMaxLength(40);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => x.TaskNumber).IsUnique();
            entity.HasIndex(x => new { x.AcademicTermId, x.Status });
            entity.HasOne(x => x.AcademicTerm)
                .WithMany()
                .HasForeignKey(x => x.AcademicTermId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Course)
                .WithMany()
                .HasForeignKey(x => x.CourseId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<MoodleCategoryMapping>(entity =>
        {
            entity.HasIndex(x => new { x.CollegeId, x.AcademicTermId }).IsUnique();
            entity.HasOne<College>().WithMany().HasForeignKey(x => x.CollegeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AcademicTerm>().WithMany().HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TeachingTaskTeacher>(entity =>
        {
            entity.HasKey(x => new { x.TeachingTaskId, x.TeacherId });
            entity.HasOne(x => x.TeachingTask)
                .WithMany(x => x.Teachers)
                .HasForeignKey(x => x.TeachingTaskId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Teacher)
                .WithMany()
                .HasForeignKey(x => x.TeacherId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TeachingTaskClass>(entity =>
        {
            entity.HasKey(x => new { x.TeachingTaskId, x.AdministrativeClassId });
            entity.HasOne(x => x.TeachingTask)
                .WithMany(x => x.Classes)
                .HasForeignKey(x => x.TeachingTaskId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.AdministrativeClass)
                .WithMany()
                .HasForeignKey(x => x.AdministrativeClassId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TeacherCourseApplication>(entity =>
        {
            entity.Property(x => x.Statement).HasMaxLength(500);
            entity.Property(x => x.ReviewComment).HasMaxLength(500);
            entity.HasIndex(x => new
            {
                x.AcademicTermId,
                x.TeacherId,
                x.CourseId
            }).IsUnique();
            entity.HasIndex(x => new { x.Status, x.AcademicTermId });
            entity.HasOne(x => x.AcademicTerm)
                .WithMany()
                .HasForeignKey(x => x.AcademicTermId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Teacher)
                .WithMany()
                .HasForeignKey(x => x.TeacherId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Course)
                .WithMany()
                .HasForeignKey(x => x.CourseId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(x => x.ReviewedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<SchedulePlan>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120);
            entity.Property(x => x.Version).HasMaxLength(30);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new { x.AcademicTermId, x.Version }).IsUnique();
            entity.HasIndex(x => new { x.AcademicTermId, x.Status });
            entity.HasOne(x => x.AcademicTerm)
                .WithMany()
                .HasForeignKey(x => x.AcademicTermId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ScheduleEntry>(entity =>
        {
            entity.Property(x => x.Kind)
                .HasDefaultValue(ScheduleEntryKind.Lecture)
                .HasSentinel((ScheduleEntryKind)0);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new
            {
                x.SchedulePlanId,
                x.DayOfWeek,
                x.StartPeriod
            });
            entity.HasOne(x => x.SchedulePlan)
                .WithMany(x => x.Entries)
                .HasForeignKey(x => x.SchedulePlanId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.TeachingTask)
                .WithMany()
                .HasForeignKey(x => x.TeachingTaskId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Classroom)
                .WithMany()
                .HasForeignKey(x => x.ClassroomId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<ScheduleTimeSlot>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(40);
            entity.HasIndex(x => new { x.AcademicTermId, x.PeriodNumber }).IsUnique();
            entity.HasOne(x => x.AcademicTerm)
                .WithMany()
                .HasForeignKey(x => x.AcademicTermId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ScheduleOptimizationSettings>(entity =>
        {
            entity.HasIndex(x => x.AcademicTermId).IsUnique();
            entity.HasOne(x => x.AcademicTerm)
                .WithMany()
                .HasForeignKey(x => x.AcademicTermId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<TeachingTaskScheduleConstraint>(entity =>
        {
            entity.Property(x => x.AllowedDayOfWeeks).HasMaxLength(20);
            entity.Property(x => x.PreferredDayOfWeeks).HasMaxLength(20);
            entity.HasIndex(x => x.TeachingTaskId).IsUnique();
            entity.HasOne(x => x.TeachingTask)
                .WithMany()
                .HasForeignKey(x => x.TeachingTaskId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.RequiredCampus)
                .WithMany()
                .HasForeignKey(x => x.RequiredCampusId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.RequiredBuilding)
                .WithMany()
                .HasForeignKey(x => x.RequiredBuildingId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.ExperimentRequiredCampus)
                .WithMany()
                .HasForeignKey(x => x.ExperimentRequiredCampusId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.ExperimentRequiredBuilding)
                .WithMany()
                .HasForeignKey(x => x.ExperimentRequiredBuildingId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TeachingTaskAllowedClassroom>(entity =>
        {
            entity.HasKey(x => new
            {
                x.TeachingTaskScheduleConstraintId,
                x.ClassroomId
            });
            entity.HasOne(x => x.TeachingTaskScheduleConstraint)
                .WithMany(x => x.AllowedClassrooms)
                .HasForeignKey(x => x.TeachingTaskScheduleConstraintId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Classroom)
                .WithMany()
                .HasForeignKey(x => x.ClassroomId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CourseGroup>(entity =>
        {
            entity.Property(x => x.Code).HasMaxLength(30);
            entity.Property(x => x.Name).HasMaxLength(100);
            entity.Property(x => x.Description).HasMaxLength(500);
            entity.HasIndex(x => x.Code).IsUnique();
        });

        builder.Entity<CourseGroupCourse>(entity =>
        {
            entity.Property(x => x.RecommendedSemester).HasDefaultValue(1);
            entity.HasIndex(x => new { x.CourseGroupId, x.CourseId }).IsUnique();
            entity.HasOne(x => x.CourseGroup)
                .WithMany(x => x.Courses)
                .HasForeignKey(x => x.CourseGroupId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Course)
                .WithMany()
                .HasForeignKey(x => x.CourseId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<PublishedScheduleOccurrence>(entity =>
        {
            entity.HasIndex(x => new { x.AcademicTermId, x.TeachingTaskId, x.Week });
            entity.HasIndex(x => new
            {
                x.AcademicTermId,
                x.Week,
                x.DayOfWeek,
                x.StartPeriod,
                x.ClassroomId
            });
            entity.HasIndex(x => new { x.SchedulePlanId, x.ClassroomId, x.Week, x.DayOfWeek, x.StartPeriod });
            entity.HasIndex(x => new { x.ScheduleEntryId, x.Week }).IsUnique();
            entity.HasOne(x => x.ScheduleEntry).WithMany().HasForeignKey(x => x.ScheduleEntryId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.TeachingTask).WithMany().HasForeignKey(x => x.TeachingTaskId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Classroom).WithMany().HasForeignKey(x => x.ClassroomId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<TeachingTaskAllowedExperimentClassroom>(entity =>
        {
            entity.HasKey(x => new { x.TeachingTaskScheduleConstraintId, x.ClassroomId });
            entity.HasOne(x => x.TeachingTaskScheduleConstraint)
                .WithMany(x => x.AllowedExperimentClassrooms)
                .HasForeignKey(x => x.TeachingTaskScheduleConstraintId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Classroom)
                .WithMany()
                .HasForeignKey(x => x.ClassroomId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AutomaticScheduleJob>(entity =>
        {
            entity.Property(x => x.ErrorMessage).HasMaxLength(2000);
            entity.HasIndex(x => x.ActiveSchedulePlanId).IsUnique();
            entity.HasIndex(x => new { x.SchedulePlanId, x.CreatedAt });
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasIndex(x => x.RequestedByUserId);
            entity.HasOne(x => x.SchedulePlan)
                .WithMany()
                .HasForeignKey(x => x.SchedulePlanId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(x => x.RequestedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<SchedulePublishJob>(entity =>
        {
            entity.Property(x => x.CurrentStep).HasMaxLength(200);
            entity.Property(x => x.ErrorMessage).HasMaxLength(2000);
            entity.HasIndex(x => x.ActiveAcademicTermId).IsUnique();
            entity.HasIndex(x => new { x.SchedulePlanId, x.CreatedAt });
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasIndex(x => x.RequestedByUserId);
            entity.HasOne(x => x.SchedulePlan)
                .WithMany()
                .HasForeignKey(x => x.SchedulePlanId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(x => x.RequestedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<ClassroomReservation>(entity =>
        {
            entity.Property(x => x.ApplicantName).HasMaxLength(50);
            entity.Property(x => x.Purpose).HasMaxLength(200);
            entity.Property(x => x.ContactPhone).HasMaxLength(30);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.Property(x => x.ReviewComment).HasMaxLength(500);
            entity.HasIndex(x => new { x.ApplicantUserId, x.Status, x.CreatedAt });
            entity.HasIndex(x => new
            {
                x.ApplicantCollegeId,
                x.Status,
                x.ReservationDate
            });
            entity.HasIndex(x => new
            {
                x.ClassroomId,
                x.ReservationDate,
                x.Status,
                x.StartPeriod
            });
            entity.HasOne(x => x.ApplicantUser)
                .WithMany()
                .HasForeignKey(x => x.ApplicantUserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.ApplicantCollege)
                .WithMany()
                .HasForeignKey(x => x.ApplicantCollegeId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.AcademicTerm)
                .WithMany()
                .HasForeignKey(x => x.AcademicTermId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Classroom)
                .WithMany()
                .HasForeignKey(x => x.ClassroomId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.ReviewedByUser)
                .WithMany()
                .HasForeignKey(x => x.ReviewedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<ExperimentProject>(entity =>
        {
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.Name).HasMaxLength(120);
            entity.Property(x => x.Description).HasMaxLength(1000);
            entity.Property(x => x.Requirements).HasMaxLength(1000);
            entity.Property(x => x.SelectionStartsAt).HasConversion<UtcDateTimeConverter>();
            entity.Property(x => x.SelectionEndsAt).HasConversion<UtcDateTimeConverter>();
            // 集中安排会为同一教学任务的每一条实验课表记录生成项目；
            // 自行安排仍由控制器保持“教学任务 + 编码”唯一。
            entity.HasIndex(x => new
            {
                x.TeachingTaskId,
                x.Code,
                x.ScheduleEntryId,
                x.ScheduleWeek
            })
                .IsUnique();
            entity.HasIndex(x => new { x.Status, x.StartDate, x.EndDate });
            entity.HasOne(x => x.TeachingTask).WithMany()
                .HasForeignKey(x => x.TeachingTaskId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => x.ScheduleEntryId);
            entity.HasOne(x => x.ScheduleEntry).WithMany()
                .HasForeignKey(x => x.ScheduleEntryId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ExperimentSession>(entity =>
        {
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new
            {
                x.ExperimentProjectId,
                x.SessionDate,
                x.StartPeriod
            });
            entity.HasIndex(x => new
            {
                x.ClassroomId,
                x.SessionDate,
                x.Status,
                x.StartPeriod
            });
            entity.HasOne(x => x.ExperimentProject).WithMany(x => x.Sessions)
                .HasForeignKey(x => x.ExperimentProjectId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Classroom).WithMany()
                .HasForeignKey(x => x.ClassroomId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ExperimentBooking>(entity =>
        {
            entity.HasIndex(x => new { x.ExperimentProjectId, x.StudentId })
                .IsUnique();
            entity.HasIndex(x => new
            {
                x.ExperimentSessionId,
                x.Status,
                x.BookedAt
            });
            entity.HasOne(x => x.ExperimentProject).WithMany(x => x.Bookings)
                .HasForeignKey(x => x.ExperimentProjectId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.ExperimentSession).WithMany(x => x.Bookings)
                .HasForeignKey(x => x.ExperimentSessionId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Student).WithMany()
                .HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ExperimentGradeSheet>(entity =>
        {
            entity.Property(x => x.ContributionWeight).HasPrecision(5, 1);
            entity.Property(x => x.PassScore).HasPrecision(5, 1);
            entity.Property(x => x.ReviewComment).HasMaxLength(500);
            entity.HasIndex(x => x.ExperimentProjectId).IsUnique();
            entity.HasOne(x => x.ExperimentProject)
                .WithOne(x => x.GradeSheet)
                .HasForeignKey<ExperimentGradeSheet>(
                    x => x.ExperimentProjectId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ExperimentGradeItem>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(60);
            entity.Property(x => x.Weight).HasPrecision(5, 1);
            entity.HasIndex(x => new
            {
                x.ExperimentGradeSheetId,
                x.SortOrder
            });
            entity.HasOne(x => x.ExperimentGradeSheet)
                .WithMany(x => x.Items)
                .HasForeignKey(x => x.ExperimentGradeSheetId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ExperimentGradeRecord>(entity =>
        {
            entity.Property(x => x.TotalScore).HasPrecision(5, 1);
            entity.Property(x => x.SubmissionReference).HasMaxLength(500);
            entity.Property(x => x.TeacherComment).HasMaxLength(500);
            entity.HasIndex(x => new
            {
                x.ExperimentGradeSheetId,
                x.StudentId
            }).IsUnique();
            entity.HasOne(x => x.ExperimentGradeSheet)
                .WithMany(x => x.Records)
                .HasForeignKey(x => x.ExperimentGradeSheetId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student).WithMany()
                .HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.ExperimentSession).WithMany()
                .HasForeignKey(x => x.ExperimentSessionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ExperimentSessionInstructor>(entity =>
        {
            entity.HasIndex(x => new { x.ExperimentSessionId, x.TeacherId })
                .IsUnique();
            entity.HasIndex(x => x.TeacherId);
            entity.HasOne(x => x.ExperimentSession).WithMany(x => x.Instructors)
                .HasForeignKey(x => x.ExperimentSessionId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Teacher).WithMany()
                .HasForeignKey(x => x.TeacherId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ExperimentCourseGrade>(entity =>
        {
            entity.Property(x => x.WeightedAverageScore).HasPrecision(5, 1);
            entity.Property(x => x.TotalWeight).HasPrecision(8, 1);
            entity.HasIndex(x => new { x.TeachingTaskId, x.StudentId })
                .IsUnique();
            entity.HasIndex(x => x.StudentId);
            entity.HasOne(x => x.TeachingTask).WithMany()
                .HasForeignKey(x => x.TeachingTaskId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student).WithMany()
                .HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ExperimentGradeItemScore>(entity =>
        {
            entity.HasKey(x => new
            {
                x.ExperimentGradeRecordId,
                x.ExperimentGradeItemId
            });
            entity.Property(x => x.Score).HasPrecision(5, 1);
            entity.Property(x => x.Comment).HasMaxLength(300);
            entity.HasOne(x => x.ExperimentGradeRecord)
                .WithMany(x => x.ItemScores)
                .HasForeignKey(x => x.ExperimentGradeRecordId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.ExperimentGradeItem)
                .WithMany(x => x.Scores)
                .HasForeignKey(x => x.ExperimentGradeItemId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<CourseSelectionRound>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120);
            entity.Property(x => x.MaxCredits).HasPrecision(6, 1);
            entity.Property(x => x.Scope)
                .HasDefaultValue(CourseSelectionScope.All)
                .HasSentinel((CourseSelectionScope)0);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new { x.AcademicTermId, x.Status });
            entity.HasOne(x => x.AcademicTerm)
                .WithMany()
                .HasForeignKey(x => x.AcademicTermId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CourseSelectionRoundGrade>(entity =>
        {
            entity.HasIndex(x => new { x.CourseSelectionRoundId, x.Grade })
                .IsUnique();
            entity.HasIndex(x => x.Grade);
            entity.HasOne(x => x.CourseSelectionRound)
                .WithMany(x => x.EligibleGrades)
                .HasForeignKey(x => x.CourseSelectionRoundId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<CourseSelectionOffering>(entity =>
        {
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new
            {
                x.CourseSelectionRoundId,
                x.TeachingTaskId
            }).IsUnique();
            entity.HasOne(x => x.CourseSelectionRound)
                .WithMany(x => x.Offerings)
                .HasForeignKey(x => x.CourseSelectionRoundId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.TeachingTask)
                .WithMany()
                .HasForeignKey(x => x.TeachingTaskId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CourseEnrollment>(entity =>
        {
            entity.HasIndex(x => new { x.CourseSelectionOfferingId, x.StudentId })
                .IsUnique();
            entity.HasIndex(x => new { x.StudentId, x.Status });
            entity.HasIndex(x => new
            {
                x.CourseSelectionOfferingId,
                x.Status,
                x.WaitlistedAt
            }).HasDatabaseName("IX_CE_Offering_Status_WaitlistedAt");
            entity.HasOne(x => x.CourseSelectionOffering)
                .WithMany(x => x.Enrollments)
                .HasForeignKey(x => x.CourseSelectionOfferingId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student)
                .WithMany()
                .HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<GradeSheet>(entity =>
        {
            entity.Property(x => x.RegularWeight).HasPrecision(5, 1);
            entity.Property(x => x.FinalWeight).HasPrecision(5, 1);
            entity.Property(x => x.ReviewComment).HasMaxLength(500);
            entity.Property(x => x.EvaluationMethod)
                .HasDefaultValue(GradeEvaluationMethod.Percentage)
                .HasSentinel((GradeEvaluationMethod)0);
            entity.HasIndex(x => x.TeachingTaskId).IsUnique();
            entity.HasIndex(x => x.Status);
            entity.HasOne(x => x.TeachingTask)
                .WithMany()
                .HasForeignKey(x => x.TeachingTaskId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<GradeItem>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(60);
            entity.Property(x => x.Weight).HasPrecision(5, 1);
            entity.Property(x => x.SourceType)
                .HasDefaultValue(GradeItemSourceType.Manual)
                .HasSentinel((GradeItemSourceType)0);
            entity.HasIndex(x => new { x.GradeSheetId, x.SortOrder });
            entity.HasOne(x => x.GradeSheet)
                .WithMany(x => x.Items)
                .HasForeignKey(x => x.GradeSheetId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<GradeRecord>(entity =>
        {
            entity.Property(x => x.RegularScore).HasPrecision(5, 1);
            entity.Property(x => x.FinalScore).HasPrecision(5, 1);
            entity.Property(x => x.TotalScore).HasPrecision(5, 1);
            entity.Property(x => x.GradePoint).HasPrecision(3, 1);
            entity.HasIndex(x => x.PublishedAt);
            entity.Property(x => x.Notes).HasMaxLength(300);
            entity.HasIndex(x => new { x.GradeSheetId, x.StudentId }).IsUnique();
            entity.HasIndex(x => new { x.StudentId, x.TotalScore });
            entity.HasOne(x => x.GradeSheet)
                .WithMany(x => x.Records)
                .HasForeignKey(x => x.GradeSheetId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student)
                .WithMany()
                .HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<GradeItemScore>(entity =>
        {
            entity.HasKey(x => new { x.GradeRecordId, x.GradeItemId });
            entity.Property(x => x.Score).HasPrecision(5, 1);
            entity.HasOne(x => x.GradeRecord)
                .WithMany(x => x.ItemScores)
                .HasForeignKey(x => x.GradeRecordId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.GradeItem)
                .WithMany(x => x.Scores)
                .HasForeignKey(x => x.GradeItemId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CourseGradeStatistic>(entity =>
        {
            entity.Property(x => x.HighestScore).HasPrecision(5, 1);
            entity.Property(x => x.AverageScore).HasPrecision(5, 1);
            entity.Property(x => x.LowestScore).HasPrecision(5, 1);
            entity.Property(x => x.PassRate).HasPrecision(5, 2);
            entity.HasIndex(x => new
            {
                x.CourseId, x.AcademicTermId, x.Scope, x.ScopeEntityId
            }).IsUnique().HasDatabaseName("UX_CourseGradeStatistics_Scope");
            entity.HasIndex(x => new { x.AcademicTermId, x.Scope, x.ScopeEntityId });
            entity.HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AcademicTerm>().WithMany().HasForeignKey(x => x.AcademicTermId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TeachingTaskGradeStatistic>(entity =>
        {
            entity.Property(x => x.HighestScore).HasPrecision(5, 1);
            entity.Property(x => x.AverageScore).HasPrecision(5, 1);
            entity.Property(x => x.MedianScore).HasPrecision(5, 1);
            entity.Property(x => x.LowestScore).HasPrecision(5, 1);
            entity.Property(x => x.StandardDeviation).HasPrecision(6, 2);
            entity.Property(x => x.PassRate).HasPrecision(5, 2);
            entity.Property(x => x.ExcellentRate).HasPrecision(5, 2);
            entity.HasIndex(x => x.GradeSheetId).IsUnique();
            entity.HasIndex(x => x.TeachingTaskId).IsUnique();
            entity.HasIndex(x => new { x.CourseId, x.AcademicTermId });
            entity.HasOne(x => x.GradeSheet).WithOne()
                .HasForeignKey<TeachingTaskGradeStatistic>(x => x.GradeSheetId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.TeachingTask).WithOne()
                .HasForeignKey<TeachingTaskGradeStatistic>(x => x.TeachingTaskId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<Course>().WithMany().HasForeignKey(x => x.CourseId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<AcademicTerm>().WithMany().HasForeignKey(x => x.AcademicTermId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TeachingTaskGradeScoreBand>(entity =>
        {
            entity.Property(x => x.Label).HasMaxLength(30);
            entity.Property(x => x.LowerBound).HasPrecision(5, 1);
            entity.Property(x => x.UpperBound).HasPrecision(5, 1);
            entity.HasIndex(x => new
            {
                x.TeachingTaskGradeStatisticId,
                x.SortOrder
            }).IsUnique();
            entity.HasOne(x => x.TeachingTaskGradeStatistic)
                .WithMany(x => x.ScoreBands)
                .HasForeignKey(x => x.TeachingTaskGradeStatisticId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<GradeScoreSubmission>(entity =>
        {
            entity.HasIndex(x => new
            {
                x.GradeRecordId,
                x.ComponentType,
                x.GradeItemId
            }).IsUnique();
            entity.HasIndex(x => x.SubmittedByUserId);
            entity.HasOne(x => x.GradeRecord)
                .WithMany(x => x.ScoreSubmissions)
                .HasForeignKey(x => x.GradeRecordId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.GradeSubmissionBatch)
                .WithMany(x => x.ScoreSubmissions)
                .HasForeignKey(x => x.GradeSubmissionBatchId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<GradeSubmissionBatch>(entity =>
        {
            entity.Property(x => x.ReviewComment).HasMaxLength(500);
            entity.HasIndex(x => new { x.GradeSheetId, x.Status });
            entity.HasIndex(x => x.SubmittedByUserId);
            entity.HasOne(x => x.GradeSheet)
                .WithMany(x => x.SubmissionBatches)
                .HasForeignKey(x => x.GradeSheetId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<GradeSubmissionBatchRecord>(entity =>
        {
            entity.HasKey(x => new
            {
                x.GradeSubmissionBatchId,
                x.GradeRecordId
            });
            entity.HasIndex(x => x.GradeRecordId);
            entity.HasOne(x => x.GradeSubmissionBatch)
                .WithMany(x => x.Records)
                .HasForeignKey(x => x.GradeSubmissionBatchId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.GradeRecord)
                .WithMany(x => x.SubmissionBatches)
                .HasForeignKey(x => x.GradeRecordId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<CourseGradeStatisticsRefreshJob>(entity =>
        {
            entity.Property(x => x.ErrorMessage).HasMaxLength(2000);
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasIndex(x => x.GradeSheetId);
            entity.HasOne<GradeSheet>().WithMany().HasForeignKey(x => x.GradeSheetId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<StudentAcademicStatistic>(entity =>
        {
            entity.Property(x => x.Gpa).HasPrecision(4, 2);
            entity.Property(x => x.WeightedAverageScore).HasPrecision(5, 2);
            entity.Property(x => x.AverageScore).HasPrecision(5, 2);
            entity.HasIndex(x => x.StudentId).IsUnique();
            entity.HasIndex(x => x.CalculatedAt);
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<StudentAcademicTermStatistic>(entity =>
        {
            entity.Property(x => x.Gpa).HasPrecision(4, 2);
            entity.Property(x => x.WeightedAverageScore).HasPrecision(5, 2);
            entity.Property(x => x.AverageScore).HasPrecision(5, 2);
            entity.HasIndex(x => new { x.StudentId, x.AcademicTermId }).IsUnique();
            entity.HasIndex(x => x.AcademicTermId);
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.AcademicTerm).WithMany().HasForeignKey(x => x.AcademicTermId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AttendanceSheet>(entity =>
        {
            entity.Property(x => x.PeriodCount).HasDefaultValue(1);
            entity.Property(x => x.Name).HasMaxLength(120);
            entity.Property(x => x.CheckInToken).HasMaxLength(64);
            entity.Property(x => x.TargetLatitude).HasPrecision(10, 7);
            entity.Property(x => x.TargetLongitude).HasPrecision(10, 7);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new { x.TeachingTaskId, x.AttendanceDate });
            entity.HasIndex(x => x.CheckInToken).IsUnique();
            entity.HasOne(x => x.TeachingTask)
                .WithMany()
                .HasForeignKey(x => x.TeachingTaskId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ExamEligibilityDecision>(entity =>
        {
            entity.HasKey(x => new { x.TeachingTaskId, x.StudentId });
            entity.Property(x => x.Comment).HasMaxLength(500);
            entity.HasOne(x => x.TeachingTask).WithMany().HasForeignKey(x => x.TeachingTaskId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AttendanceRecord>(entity =>
        {
            entity.HasKey(x => new { x.AttendanceSheetId, x.StudentId });
            entity.Property(x => x.Notes).HasMaxLength(300);
            entity.Property(x => x.AppealReason).HasMaxLength(500);
            entity.Property(x => x.AppealReviewComment).HasMaxLength(300);
            entity.Property(x => x.CheckInLatitude).HasPrecision(10, 7);
            entity.Property(x => x.CheckInLongitude).HasPrecision(10, 7);
            entity.HasIndex(x => x.AppealStatus);
            entity.HasOne(x => x.AttendanceSheet)
                .WithMany(x => x.Records)
                .HasForeignKey(x => x.AttendanceSheetId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student)
                .WithMany()
                .HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<AttendanceCheckInAttempt>(entity =>
        {
            entity.Property(x => x.FailureCode).HasMaxLength(64);
            entity.Property(x => x.DeviceIdentifierHash).HasMaxLength(64);
            entity.Property(x => x.DevicePlatform).HasMaxLength(32);
            entity.Property(x => x.IpAddress).HasMaxLength(64);
            entity.Property(x => x.UserAgent).HasMaxLength(500);
            entity.Property(x => x.RiskFlags).HasMaxLength(300);
            entity.Property(x => x.Latitude).HasPrecision(10, 7);
            entity.Property(x => x.Longitude).HasPrecision(10, 7);
            entity.HasIndex(x => new { x.AttendanceSheetId, x.StudentId, x.CreatedAt });
            entity.HasIndex(x => new { x.DeviceIdentifierHash, x.CreatedAt });
            entity.HasIndex(x => new { x.IpAddress, x.CreatedAt });
            entity.HasOne(x => x.AttendanceSheet)
                .WithMany(x => x.CheckInAttempts)
                .HasForeignKey(x => x.AttendanceSheetId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student)
                .WithMany()
                .HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ExamPlan>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new { x.AcademicTermId, x.Status });
            entity.HasOne(x => x.AcademicTerm).WithMany()
                .HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ExamSession>(entity =>
        {
            // Exam slot times are China-local wall-clock times, not instants.
            // Keep their existing API representation offset-free.
            entity.Property(x => x.StartsAt).HasConversion<UnspecifiedDateTimeConverter>();
            entity.Property(x => x.EndsAt).HasConversion<UnspecifiedDateTimeConverter>();
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new { x.ExamPlanId, x.StartsAt });
            entity.HasIndex(x => x.TeachingTaskId);
            entity.HasIndex(x => new { x.ExamPlanId, x.ExamDate });
            entity.HasIndex(x => x.RequiredBuildingId);
            entity.Property(x => x.RequiredBuildingIds).HasColumnType("longtext");
            entity.HasOne(x => x.ExamPlan).WithMany(x => x.Sessions)
                .HasForeignKey(x => x.ExamPlanId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.TeachingTask).WithMany()
                .HasForeignKey(x => x.TeachingTaskId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Classroom).WithMany()
                .HasForeignKey(x => x.ClassroomId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(x => x.RequiredBuilding).WithMany()
                .HasForeignKey(x => x.RequiredBuildingId).OnDelete(DeleteBehavior.SetNull);
        });
        builder.Entity<ExamSessionInvigilator>(entity =>
        {
            entity.HasKey(x => new { x.ExamSessionId, x.TeacherId });
            entity.HasOne(x => x.ExamSession).WithMany(x => x.Invigilators)
                .HasForeignKey(x => x.ExamSessionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Teacher).WithMany()
                .HasForeignKey(x => x.TeacherId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ExamRoomAssignment>(entity =>
        {
            entity.ToTable("ExamRooms");
            entity.Property(x => x.StartsAt).HasConversion<UnspecifiedDateTimeConverter>();
            entity.Property(x => x.EndsAt).HasConversion<UnspecifiedDateTimeConverter>();
            entity.HasIndex(x => new { x.ExamPlanId, x.StartsAt })
                .HasDatabaseName("IX_ExamRooms_Plan_Time");
            entity.HasIndex(x => new
                {
                    x.ExamPlanId,
                    x.ClassroomId,
                    x.StartsAt
                })
                .HasDatabaseName("IX_ExamRooms_Plan_Room_Time");
            entity.HasIndex(x => x.CourseId)
                .HasDatabaseName("IX_ExamRooms_CourseId");
            entity.HasOne(x => x.ExamPlan).WithMany(x => x.Rooms)
                .HasForeignKey(x => x.ExamPlanId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Course).WithMany()
                .HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Classroom).WithMany()
                .HasForeignKey(x => x.ClassroomId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ExamRoomSession>(entity =>
        {
            entity.ToTable("ExamRoomSessions");
            entity.HasKey(x => new { x.ExamRoomId, x.ExamSessionId });
            entity.HasIndex(x => x.ExamSessionId)
                .HasDatabaseName("IX_ExamRoomSessions_SessionId");
            entity.HasOne(x => x.ExamRoom).WithMany(x => x.SessionLinks)
                .HasForeignKey(x => x.ExamRoomId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.ExamSession).WithMany(x => x.RoomLinks)
                .HasForeignKey(x => x.ExamSessionId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ExamSeatAssignment>(entity =>
        {
            entity.ToTable("ExamSeats");
            entity.HasKey(x => new { x.ExamRoomId, x.StudentId });
            entity.HasIndex(x => new { x.ExamSessionId, x.StudentId })
                .IsUnique()
                .HasDatabaseName("UX_ExamSeats_Session_Student");
            entity.HasIndex(x => x.StudentId)
                .HasDatabaseName("IX_ExamSeats_StudentId");
            entity.HasOne(x => x.ExamRoom).WithMany(x => x.Seats)
                .HasForeignKey(x => x.ExamRoomId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.ExamSession).WithMany(x => x.SeatAssignments)
                .HasForeignKey(x => x.ExamSessionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Student).WithMany()
                .HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ExamRoomInvigilator>(entity =>
        {
            entity.ToTable("ExamRoomInvigilators");
            entity.HasKey(x => new { x.ExamRoomId, x.TeacherId });
            entity.HasIndex(x => x.TeacherId)
                .HasDatabaseName("IX_ExamRoomInvigilators_TeacherId");
            entity.HasOne(x => x.ExamRoom).WithMany(x => x.Invigilators)
                .HasForeignKey(x => x.ExamRoomId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Teacher).WithMany()
                .HasForeignKey(x => x.TeacherId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ExamArrangementJob>(entity =>
        {
            entity.Property(x => x.CurrentStep).HasMaxLength(200);
            entity.Property(x => x.ResultMessage).HasMaxLength(2000);
            entity.Property(x => x.ErrorMessage).HasMaxLength(2000);
            entity.HasIndex(x => new { x.Kind, x.ActivePlanId })
                .IsUnique()
                .HasDatabaseName("UX_ExamArrangementJobs_Kind_ActivePlan");
            entity.HasIndex(x => new { x.Kind, x.PlanId, x.CreatedAt })
                .HasDatabaseName("IX_ExamArrangementJobs_Kind_Plan_CreatedAt");
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasIndex(x => x.RequestedByUserId);
        });
        builder.Entity<ExamSignInExportJob>(entity =>
        {
            entity.Property(x => x.CurrentStep).HasMaxLength(200);
            entity.Property(x => x.FilterJson).HasMaxLength(1000);
            entity.Property(x => x.FileName).HasMaxLength(200);
            entity.Property(x => x.ErrorMessage).HasMaxLength(2000);
            entity.HasIndex(x => new { x.PlanId, x.CreatedAt });
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasIndex(x => x.RequestedByUserId);
        });
        builder.Entity<MakeupExamPlan>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new { x.AcademicTermId, x.Status });
            entity.HasOne(x => x.AcademicTerm).WithMany()
                .HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<MakeupExamSession>(entity =>
        {
            // Makeup-exam slot times follow the same wall-clock convention.
            entity.Property(x => x.StartsAt).HasConversion<UnspecifiedDateTimeConverter>();
            entity.Property(x => x.EndsAt).HasConversion<UnspecifiedDateTimeConverter>();
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new { x.MakeupExamPlanId, x.StartsAt });
            entity.HasIndex(x => x.TeachingTaskId);
            entity.HasIndex(x => new { x.MakeupExamPlanId, x.ExamDate });
            entity.HasIndex(x => x.RequiredBuildingId);
            entity.Property(x => x.RequiredBuildingIds).HasColumnType("longtext");
            entity.HasOne(x => x.MakeupExamPlan).WithMany(x => x.Sessions)
                .HasForeignKey(x => x.MakeupExamPlanId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.TeachingTask).WithMany()
                .HasForeignKey(x => x.TeachingTaskId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Classroom).WithMany()
                .HasForeignKey(x => x.ClassroomId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(x => x.RequiredBuilding).WithMany()
                .HasForeignKey(x => x.RequiredBuildingId).OnDelete(DeleteBehavior.SetNull);
        });
        builder.Entity<MakeupExamSessionInvigilator>(entity =>
        {
            entity.HasKey(x => new { x.MakeupExamSessionId, x.TeacherId });
            entity.HasOne(x => x.MakeupExamSession).WithMany(x => x.Invigilators)
                .HasForeignKey(x => x.MakeupExamSessionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Teacher).WithMany()
                .HasForeignKey(x => x.TeacherId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<MakeupExamEnrollment>(entity =>
        {
            entity.HasKey(x => new { x.MakeupExamSessionId, x.StudentId });
            entity.HasIndex(x => new { x.StudentId, x.MakeupExamSessionId });
            entity.Property(x => x.MakeupScore).HasPrecision(5, 1);
            entity.HasOne(x => x.MakeupExamSession).WithMany(x => x.Enrollments)
                .HasForeignKey(x => x.MakeupExamSessionId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student).WithMany()
                .HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.SourceGradeRecord).WithMany()
                .HasForeignKey(x => x.SourceGradeRecordId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(x => x.SourceDeferredExam).WithMany()
                .HasForeignKey(x => x.SourceDeferredExamId).OnDelete(DeleteBehavior.SetNull);
        });
        builder.Entity<MakeupExamAutoJob>(entity =>
        {
            entity.Property(x => x.ErrorMessage).HasMaxLength(2000);
            entity.HasIndex(x => new { x.MakeupExamPlanId, x.CreatedAt });
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasOne(x => x.MakeupExamPlan).WithMany()
                .HasForeignKey(x => x.MakeupExamPlanId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<StudentStatusChange>(entity =>
        {
            entity.Property(x => x.State).IsConcurrencyToken();
            entity.Property(x => x.UpdatedAt).IsConcurrencyToken();
            entity.Property(x => x.Reason).HasMaxLength(1000);
            entity.Property(x => x.ReviewComment).HasMaxLength(500);
            entity.HasIndex(x => new { x.StudentId, x.State });
            entity.HasOne(x => x.Student).WithMany()
                .HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.AffectedTerm).WithMany()
                .HasForeignKey(x => x.AffectedTermId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.OriginalClass).WithMany()
                .HasForeignKey(x => x.OriginalClassId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.TargetClass).WithMany()
                .HasForeignKey(x => x.TargetClassId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<StudentStatusChangeCourseEffect>(entity =>
        {
            entity.HasIndex(x => new { x.StudentId, x.TeachingTaskId }).IsUnique();
            entity.HasOne(x => x.StudentStatusChange).WithMany()
                .HasForeignKey(x => x.StudentStatusChangeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Student>().WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TeachingTask>().WithMany().HasForeignKey(x => x.TeachingTaskId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<StudentStatusChangeGradeArchive>(entity =>
        {
            entity.HasIndex(x => new { x.StudentStatusChangeId, x.OriginalGradeRecordId }).IsUnique();
            entity.HasIndex(x => new { x.StudentId, x.TeachingTaskId });
            entity.HasOne(x => x.StudentStatusChange).WithMany()
                .HasForeignKey(x => x.StudentStatusChangeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Student>().WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TeachingTask>().WithMany().HasForeignKey(x => x.TeachingTaskId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<GradeSheet>().WithMany().HasForeignKey(x => x.GradeSheetId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<StudentMilitaryDischargeReport>(entity =>
        {
            entity.HasIndex(x => new { x.StudentId, x.ReportedAt });
            entity.HasOne<Student>().WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.EnlistmentChange).WithMany().HasForeignKey(x => x.EnlistmentChangeId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<StudentStatusChangeExperimentEffect>(entity =>
        {
            entity.HasIndex(x => new { x.StudentStatusChangeId, x.ExperimentBookingId }).IsUnique();
            entity.HasOne(x => x.StudentStatusChange).WithMany().HasForeignKey(x => x.StudentStatusChangeId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ExperimentBooking>().WithMany().HasForeignKey(x => x.ExperimentBookingId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ExperimentSession>().WithMany().HasForeignKey(x => x.ExperimentSessionId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Student>().WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<StudentDisciplineType>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(100).IsRequired();
            entity.HasIndex(x => x.Name).IsUnique();
        });
        builder.Entity<StudentDiscipline>(entity =>
        {
            entity.Property(x => x.State).IsConcurrencyToken();
            entity.Property(x => x.DisciplineType).HasMaxLength(100).IsRequired();
            entity.Property(x => x.Facts).HasMaxLength(4000).IsRequired();
            entity.Property(x => x.Basis).HasMaxLength(2000).IsRequired();
            entity.Property(x => x.DecisionNumber).HasMaxLength(200).IsRequired();
            entity.Property(x => x.DecisionAuthority).HasMaxLength(200).IsRequired();
            entity.HasIndex(x => new { x.StudentId, x.State });
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<StudentDisciplineEvent>(entity =>
        {
            entity.Property(x => x.Comment).HasMaxLength(1000);
            entity.HasIndex(x => new { x.StudentDisciplineId, x.OccurredAt });
            entity.HasOne(x => x.StudentDiscipline).WithMany(x => x.Events)
                .HasForeignKey(x => x.StudentDisciplineId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<StudentStatusChangeEvent>(entity =>
        {
            entity.Property(x => x.Comment).HasMaxLength(500);
            entity.HasIndex(x => new { x.StudentStatusChangeId, x.OccurredAt });
            entity.HasOne(x => x.StudentStatusChange).WithMany()
                .HasForeignKey(x => x.StudentStatusChangeId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<GraduationThesisBatch>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120);
            entity.Property(x => x.Revision).IsConcurrencyToken();
            entity.HasIndex(x => new { x.CollegeId, x.GraduationYear, x.AcademicTermId }).IsUnique();
            entity.HasOne(x => x.College).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.AcademicTerm).WithMany().OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ThesisTopic>(entity =>
        {
            entity.Property(x => x.Title).HasMaxLength(200);
            entity.Property(x => x.Requirements).HasMaxLength(4000);
            entity.Property(x => x.ReviewNote).HasMaxLength(1000);
            entity.Property(x => x.Revision).IsConcurrencyToken();
            entity.HasIndex(x => new { x.BatchId, x.Status });
            entity.HasOne(x => x.Batch).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Advisor).WithMany().OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ThesisProcessRecord>(entity =>
        {
            entity.Property(x => x.Content).HasMaxLength(4000);
            entity.Property(x => x.AssignmentTitle).HasMaxLength(200);
            entity.Property(x => x.ProposedTitle).HasMaxLength(200);
            entity.Property(x => x.AdvisorNote).HasMaxLength(1000);
            entity.Property(x => x.CollegeNote).HasMaxLength(1000);
            entity.Property(x => x.Revision).IsConcurrencyToken();
            entity.HasIndex(x => new { x.ProjectId, x.Kind, x.CreatedAt });
            entity.HasOne(x => x.Project).WithMany().OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ThesisSelectionApplication>(entity =>
        {
            entity.Property(x => x.Title).HasMaxLength(200);
            entity.Property(x => x.Statement).HasMaxLength(4000);
            entity.Property(x => x.AdvisorNote).HasMaxLength(1000);
            entity.Property(x => x.CollegeNote).HasMaxLength(1000);
            entity.Property(x => x.Revision).IsConcurrencyToken();
            entity.HasIndex(x => new { x.ProjectId, x.Status });
            entity.HasIndex(x => new { x.TopicId, x.Status });
            entity.HasOne(x => x.Project).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Topic).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Advisor).WithMany().OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<GraduationThesisProject>(entity =>
        {
            entity.Property(x => x.EligibilityNote).HasMaxLength(1000);
            entity.Property(x => x.Title).HasMaxLength(200);
            entity.Property(x => x.Revision).IsConcurrencyToken();
            entity.HasIndex(x => new { x.StudentId, x.GraduationYear }).IsUnique();
            entity.HasOne(x => x.Batch).WithMany(x => x.Projects).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Student).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Advisor).WithMany().OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ThesisFinalSubmission>(entity =>
        {
            entity.Property(x => x.AdvisorNote).HasMaxLength(1000);
            entity.Property(x => x.StudentNote).HasMaxLength(1000);
            entity.Property(x => x.ReviewNote).HasMaxLength(1000);
            entity.HasIndex(x => new { x.ProjectId, x.Version }).IsUnique();
            entity.HasOne(x => x.Project).WithMany().OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ThesisManuscript>(entity =>
        {
            entity.Property(x => x.AdvisorScore).HasPrecision(5, 2);
            entity.Property(x => x.ReviewerScore).HasPrecision(5, 2);
            entity.Property(x => x.StudentNote).HasMaxLength(1000);
            entity.Property(x => x.AdvisorNote).HasMaxLength(1000);
            entity.Property(x => x.ReviewerNote).HasMaxLength(1000);
            entity.HasIndex(x => new { x.ProjectId, x.Version }).IsUnique();
            entity.HasOne(x => x.Project).WithMany(x => x.Manuscripts).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Reviewer).WithMany().OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ThesisDefensePanel>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120);
            entity.Property(x => x.Location).HasMaxLength(200);
            entity.Property(x => x.Revision).IsConcurrencyToken();
            entity.HasIndex(x => new { x.BatchId, x.Name }).IsUnique();
            entity.HasOne(x => x.Batch).WithMany().OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Chair).WithMany().OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ThesisDefensePanelMember>(entity =>
        {
            entity.ToTable("ThesisDefensePanelMembers");
            entity.HasKey(x => new { x.PanelId, x.TeacherId });
            entity.HasOne(x => x.Panel).WithMany(x => x.Members).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Teacher).WithMany().OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ThesisDefenseRound>(entity =>
        {
            entity.Property(x => x.AdvisorScore).HasPrecision(5, 2);
            entity.Property(x => x.ReviewerScore).HasPrecision(5, 2);
            entity.Property(x => x.DefenseScore).HasPrecision(5, 2);
            entity.Property(x => x.Score).HasPrecision(5, 2);
            entity.Property(x => x.Note).HasMaxLength(1000);
            entity.HasIndex(x => new { x.ProjectId, x.Round }).IsUnique();
            entity.HasOne(x => x.Project).WithMany(x => x.DefenseRounds).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Panel).WithMany(x => x.Rounds).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ThesisManuscript>().WithMany().HasForeignKey(x => x.ManuscriptId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ThesisProposalSubmission>(entity =>
        {
            entity.Property(x => x.Title).HasMaxLength(200);
            entity.Property(x => x.Note).HasMaxLength(1000);
            entity.Property(x => x.ReviewNote).HasMaxLength(1000);
            entity.HasIndex(x => new { x.ProjectId, x.Version }).IsUnique();
            entity.HasOne(x => x.Project).WithMany(x => x.Submissions).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Teacher>().WithMany().HasForeignKey(x => x.AdvisorId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ThesisAssignmentChange>(entity =>
        {
            entity.Property(x => x.Title).HasMaxLength(200);
            entity.Property(x => x.PreviousTitle).HasMaxLength(200);
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.HasOne(x => x.Project).WithMany().OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<GraduationAuditBatch>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.Property(x => x.CalculationError).HasMaxLength(2000);
            entity.HasIndex(x => new { x.GraduationYear, x.EnrollmentYear });
            entity.HasIndex(x => x.Status);
        });
        builder.Entity<GraduationAuditResult>(entity =>
        {
            entity.Property(x => x.RequiredCredits).HasPrecision(6, 2);
            entity.Property(x => x.EarnedCredits).HasPrecision(6, 2);
            entity.Property(x => x.MissingCourseNames).HasMaxLength(2000);
            entity.Property(x => x.MissingCourseNamesEn).HasMaxLength(2000);
            entity.Property(x => x.ReviewComment).HasMaxLength(500);
            entity.HasIndex(x => new { x.GraduationAuditBatchId, x.StudentId })
                .IsUnique();
            entity.HasIndex(x => new { x.Conclusion, x.IsOverridden });
            entity.HasOne(x => x.GraduationAuditBatch).WithMany(x => x.Results)
                .HasForeignKey(x => x.GraduationAuditBatchId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student).WithMany()
                .HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.CurriculumPlan).WithMany()
                .HasForeignKey(x => x.CurriculumPlanId).OnDelete(DeleteBehavior.SetNull);
        });
        builder.Entity<DegreeAwardBatch>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120);
            entity.Property(x => x.DegreeName).HasMaxLength(80);
            entity.Property(x => x.MinimumGradePoint).HasPrecision(3, 2);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.Property(x => x.CalculationError).HasMaxLength(2000);
            entity.HasIndex(x => new { x.GraduationYear, x.Status });
        });
        builder.Entity<DegreeAwardResult>(entity =>
        {
            entity.Property(x => x.ThesisTitle).HasMaxLength(200);
            entity.Property(x => x.ThesisScore).HasPrecision(5, 2);
            entity.Property(x => x.AverageGradePoint).HasPrecision(4, 2);
            entity.Property(x => x.ExceptionReason).HasMaxLength(500);
            entity.Property(x => x.ExceptionReasonEn).HasMaxLength(500);
            entity.Property(x => x.ReviewComment).HasMaxLength(500);
            entity.HasIndex(x => new { x.DegreeAwardBatchId, x.StudentId }).IsUnique();
            entity.HasIndex(x => new { x.Conclusion, x.IsOverridden });
            entity.HasOne(x => x.DegreeAwardBatch).WithMany(x => x.Results)
                .HasForeignKey(x => x.DegreeAwardBatchId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student).WithMany()
                .HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.GraduationAuditResult).WithMany()
                .HasForeignKey(x => x.GraduationAuditResultId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<GraduationClearanceBatch>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new { x.GraduationYear, x.Status });
        });
        builder.Entity<GraduationClearanceItem>(entity =>
        {
            entity.Property(x => x.Code).HasMaxLength(30);
            entity.Property(x => x.Name).HasMaxLength(100);
            entity.Property(x => x.ResponsibleUnit).HasMaxLength(100);
            entity.Property(x => x.ResponsibleRole).HasMaxLength(30);
            entity.HasIndex(x => new { x.GraduationClearanceBatchId, x.Code }).IsUnique();
            entity.HasOne(x => x.GraduationClearanceBatch).WithMany(x => x.Items)
                .HasForeignKey(x => x.GraduationClearanceBatchId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<GraduationClearanceRecord>(entity =>
        {
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new { x.GraduationClearanceItemId, x.StudentId })
                .IsUnique();
            entity.HasIndex(x => new { x.StudentId, x.Status });
            entity.HasOne(x => x.GraduationClearanceItem).WithMany(x => x.Records)
                .HasForeignKey(x => x.GraduationClearanceItemId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student).WithMany()
                .HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CourseExemption>(entity =>
        {
            entity.Property(x => x.ReviewerRoleSnapshot).HasMaxLength(32);
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.Property(x => x.ReviewComment).HasMaxLength(500);
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasIndex(x => new { x.StudentId, x.TeachingTaskId }).IsUnique();
            entity.HasOne(x => x.Student).WithMany()
                .HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.TeachingTask).WithMany()
                .HasForeignKey(x => x.TeachingTaskId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<DeferredExam>(entity =>
        {
            entity.Property(x => x.ReviewerRoleSnapshot).HasMaxLength(32);
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.Property(x => x.ReviewComment).HasMaxLength(500);
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasIndex(x => new { x.StudentId, x.TeachingTaskId }).IsUnique();
            entity.HasOne(x => x.Student).WithMany()
                .HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.TeachingTask).WithMany()
                .HasForeignKey(x => x.TeachingTaskId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<GradeModification>(entity =>
        {
            entity.Property(x => x.CurrentScore).HasPrecision(5, 1);
            entity.Property(x => x.RequestedScore).HasPrecision(5, 1);
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.Property(x => x.ReviewComment).HasMaxLength(500);
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasOne(x => x.GradeRecord).WithMany()
                .HasForeignKey(x => x.GradeRecordId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<GradeAppeal>(entity =>
        {
            entity.Property(x => x.Reason).HasMaxLength(1000);
            entity.Property(x => x.TeacherResponse).HasMaxLength(1000);
            entity.HasIndex(x => new { x.GradeRecordId, x.Status });
            entity.HasIndex(x => new { x.StudentId, x.SubmittedAt });
            entity.HasOne(x => x.GradeRecord).WithMany().HasForeignKey(x => x.GradeRecordId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.GradeModification).WithOne(x => x.GradeAppeal)
                .HasForeignKey<GradeAppeal>(x => x.GradeModificationId)
                .OnDelete(DeleteBehavior.SetNull);
        });
        builder.Entity<TeachingMonitoringSetting>(entity =>
        {
            entity.HasIndex(x => x.AcademicTermId).IsUnique();
            entity.HasOne(x => x.AcademicTerm).WithMany()
                .HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<TeachingMonitoringReminder>(entity =>
        {
            entity.Property(x => x.Message).HasMaxLength(500);
            entity.HasIndex(x => new { x.TeachingTaskId, x.Kind, x.SentAt });
            entity.HasOne(x => x.TeachingTask).WithMany()
                .HasForeignKey(x => x.TeachingTaskId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<OtherExamBatch>(entity =>
        {
            entity.Property(x => x.ExamCode).HasMaxLength(60);
            entity.Property(x => x.Name).HasMaxLength(150);
            entity.Property(x => x.Organizer).HasMaxLength(150);
            entity.Property(x => x.LevelOptions).HasMaxLength(500);
            entity.Property(x => x.MaxScore).HasPrecision(8, 2);
            entity.HasIndex(x => new { x.Status, x.ExamDate });
        });
        builder.Entity<OtherExamResult>(entity =>
        {
            entity.Property(x => x.Score).HasPrecision(8, 2);
            entity.Property(x => x.Level).HasMaxLength(50);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new { x.OtherExamBatchId, x.StudentId, x.AttemptNumber }).IsUnique();
            entity.HasIndex(x => new { x.StudentId, x.OtherExamBatchId });
            entity.HasOne(x => x.OtherExamBatch).WithMany(x => x.Results)
                .HasForeignKey(x => x.OtherExamBatchId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student).WithMany()
                .HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<PhysicalTestBatch>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(150);
            entity.Property(x => x.AcademicYear).HasMaxLength(20);
            entity.Property(x => x.StandardVersion).HasMaxLength(100);
            entity.HasIndex(x => new { x.AcademicYear, x.TestDate });
        });
        builder.Entity<PhysicalTestRecord>(entity =>
        {
            entity.Property(x => x.SpecialReason).HasMaxLength(500);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.Property(x => x.StandardScore).HasPrecision(5, 1);
            entity.Property(x => x.BonusScore).HasPrecision(4, 1);
            entity.Property(x => x.TotalScore).HasPrecision(5, 1);
            entity.HasIndex(x => new { x.PhysicalTestBatchId, x.StudentId }).IsUnique();
            entity.HasIndex(x => new { x.StudentId, x.PhysicalTestBatchId });
            entity.HasOne(x => x.PhysicalTestBatch).WithMany(x => x.Records)
                .HasForeignKey(x => x.PhysicalTestBatchId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student).WithMany()
                .HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<PhysicalTestItemResult>(entity =>
        {
            entity.Property(x => x.Value).HasPrecision(8, 2);
            entity.Property(x => x.Unit).HasMaxLength(20);
            entity.Property(x => x.Score).HasPrecision(5, 1);
            entity.Property(x => x.BonusScore).HasPrecision(4, 1);
            entity.Property(x => x.Weight).HasPrecision(4, 2);
            entity.Property(x => x.WeightedScore).HasPrecision(5, 1);
            entity.HasIndex(x => new { x.PhysicalTestRecordId, x.ItemCode }).IsUnique();
            entity.HasOne(x => x.PhysicalTestRecord).WithMany(x => x.Items)
                .HasForeignKey(x => x.PhysicalTestRecordId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<DormitoryBuilding>(entity =>
        {
            entity.Property(x => x.Code).HasMaxLength(30);
            entity.Property(x => x.Name).HasMaxLength(100);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => x.Code).IsUnique();
            entity.HasOne(x => x.Campus).WithMany().HasForeignKey(x => x.CampusId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<DormitoryRoom>(entity =>
        {
            entity.Property(x => x.RoomNumber).HasMaxLength(30);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new { x.DormitoryBuildingId, x.RoomNumber }).IsUnique();
            entity.HasOne(x => x.DormitoryBuilding).WithMany(x => x.Rooms)
                .HasForeignKey(x => x.DormitoryBuildingId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<DormitoryBed>(entity =>
        {
            entity.Property(x => x.BedNumber).HasMaxLength(20);
            entity.HasIndex(x => new { x.DormitoryRoomId, x.BedNumber }).IsUnique();
            entity.HasOne(x => x.DormitoryRoom).WithMany(x => x.Beds)
                .HasForeignKey(x => x.DormitoryRoomId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<DormitoryOccupancy>(entity =>
        {
            entity.HasIndex(x => x.StudentId).IsUnique();
            entity.HasIndex(x => x.DormitoryBedId).IsUnique();
            entity.HasOne(x => x.DormitoryBed).WithOne(x => x.Occupancy)
                .HasForeignKey<DormitoryOccupancy>(x => x.DormitoryBedId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Student).WithMany()
                .HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<DormitoryAllocationBatch>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(150);
            entity.Property(x => x.RequestPayload).HasColumnType("longtext");
            entity.Property(x => x.ResultPayload).HasColumnType("longtext");
            entity.Property(x => x.ErrorMessage).HasMaxLength(2000);
            entity.HasIndex(x => x.CreatedAt);
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasOne(x => x.CreatedByUser).WithMany().HasForeignKey(x => x.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<DormitoryStayHistory>(entity =>
        {
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.HasIndex(x => new { x.StudentId, x.OccurredAt });
            entity.HasIndex(x => new { x.StudentId, x.EffectiveDate });
            entity.HasIndex(x => x.DormitoryAllocationBatchId);
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.FromBed).WithMany().HasForeignKey(x => x.FromBedId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.ToBed).WithMany().HasForeignKey(x => x.ToBedId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.DormitoryAllocationBatch).WithMany()
                .HasForeignKey(x => x.DormitoryAllocationBatchId).OnDelete(DeleteBehavior.SetNull);
        });
        builder.Entity<DormitoryApplication>(entity =>
        {
            entity.Property(x => x.Reason).HasMaxLength(1000);
            entity.Property(x => x.CounselorComment).HasMaxLength(500);
            entity.Property(x => x.FinalComment).HasMaxLength(500);
            entity.HasIndex(x => new { x.StudentId, x.Status });
            entity.HasIndex(x => new { x.Status, x.SubmittedAt });
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.PreferredBuilding).WithMany().HasForeignKey(x => x.PreferredBuildingId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(x => x.PreferredRoom).WithMany().HasForeignKey(x => x.PreferredRoomId)
                .OnDelete(DeleteBehavior.SetNull);
        });
        builder.Entity<DormitoryHygieneBatch>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(150);
            entity.Property(x => x.Inspector).HasMaxLength(100);
            entity.HasIndex(x => new { x.Status, x.InspectionDate });
        });
        builder.Entity<DormitoryHygieneScore>(entity =>
        {
            entity.Property(x => x.FloorScore).HasPrecision(4, 1);
            entity.Property(x => x.BeddingScore).HasPrecision(4, 1);
            entity.Property(x => x.BelongingsScore).HasPrecision(4, 1);
            entity.Property(x => x.FacilitiesScore).HasPrecision(4, 1);
            entity.Property(x => x.SafetyScore).HasPrecision(4, 1);
            entity.Property(x => x.TotalScore).HasPrecision(5, 1);
            entity.Property(x => x.Issues).HasMaxLength(1000);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new { x.DormitoryHygieneBatchId, x.DormitoryRoomId }).IsUnique();
            entity.HasIndex(x => new { x.DormitoryRoomId, x.DormitoryHygieneBatchId });
            entity.HasOne(x => x.DormitoryHygieneBatch).WithMany(x => x.Scores)
                .HasForeignKey(x => x.DormitoryHygieneBatchId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.DormitoryRoom).WithMany(x => x.HygieneScores)
                .HasForeignKey(x => x.DormitoryRoomId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<DormitoryHygieneCalculation>(entity =>
        {
            entity.Property(x => x.ErrorMessage).HasMaxLength(2000);
            entity.HasIndex(x => new { x.AcademicTermId, x.Status, x.CreatedAt });
            entity.HasOne(x => x.AcademicTerm).WithMany().HasForeignKey(x => x.AcademicTermId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.CreatedByUser).WithMany().HasForeignKey(x => x.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<DormitoryHygieneCalculationBatch>(entity =>
        {
            entity.HasIndex(x => new { x.DormitoryHygieneCalculationId, x.DormitoryHygieneBatchId }).IsUnique();
            entity.HasOne(x => x.DormitoryHygieneCalculation).WithMany(x => x.SelectedBatches)
                .HasForeignKey(x => x.DormitoryHygieneCalculationId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.DormitoryHygieneBatch).WithMany()
                .HasForeignKey(x => x.DormitoryHygieneBatchId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<DormitoryHygieneStudentSummary>(entity =>
        {
            entity.Property(x => x.AverageScore).HasPrecision(5, 2);
            entity.HasIndex(x => new { x.DormitoryHygieneCalculationId, x.StudentId }).IsUnique();
            entity.HasIndex(x => new { x.AcademicTermId, x.StudentId });
            entity.HasOne(x => x.DormitoryHygieneCalculation).WithMany(x => x.Results)
                .HasForeignKey(x => x.DormitoryHygieneCalculationId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.AcademicTerm).WithMany().HasForeignKey(x => x.AcademicTermId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ComprehensiveAssessmentScheme>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(150);
            entity.Property(x => x.Notes).HasMaxLength(1000);
            entity.HasIndex(x => new { x.CollegeId, x.Status, x.CreatedAt });
            entity.HasOne(x => x.College).WithMany().HasForeignKey(x => x.CollegeId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.CreatedByUser).WithMany().HasForeignKey(x => x.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ComprehensiveAssessmentDimension>(entity =>
        {
            entity.Property(x => x.Code).HasMaxLength(50);
            entity.Property(x => x.Name).HasMaxLength(100);
            entity.Property(x => x.Weight).HasPrecision(5, 2);
            entity.Property(x => x.MaxScore).HasPrecision(7, 2);
            entity.Property(x => x.SettingsJson).HasColumnType("text");
            entity.HasIndex(x => new { x.ComprehensiveAssessmentSchemeId, x.Code }).IsUnique();
            entity.HasOne(x => x.Scheme).WithMany(x => x.Dimensions)
                .HasForeignKey(x => x.ComprehensiveAssessmentSchemeId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<ComprehensiveAssessmentRule>(entity =>
        {
            entity.Property(x => x.Category).HasMaxLength(100);
            entity.Property(x => x.Level).HasMaxLength(100);
            entity.Property(x => x.Score).HasPrecision(7, 2);
            entity.Property(x => x.CategoryCap).HasPrecision(7, 2);
            entity.HasIndex(x => new { x.ComprehensiveAssessmentSchemeId, x.ComprehensiveAssessmentDimensionId, x.Category, x.Level }).IsUnique();
            entity.HasOne(x => x.Scheme).WithMany(x => x.Rules)
                .HasForeignKey(x => x.ComprehensiveAssessmentSchemeId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Dimension).WithMany()
                .HasForeignKey(x => x.ComprehensiveAssessmentDimensionId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<ComprehensiveAssessmentBatch>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(150);
            entity.Property(x => x.AcademicYear).HasMaxLength(20);
            entity.Property(x => x.CalculationError).HasMaxLength(2000);
            entity.Property(x => x.LiveCalculationError).HasMaxLength(2000);
            entity.Property(x => x.PendingCalculationMode)
                .HasDefaultValue(ComprehensiveAssessmentCalculationMode.Final);
            entity.Property(x => x.Notes).HasMaxLength(1000);
            entity.HasIndex(x => new { x.AcademicYear, x.CollegeId, x.Status, x.CreatedAt });
            entity.HasIndex(x => new { x.LiveEstimationEnabled, x.Status, x.LiveCalculationStatus, x.LiveCalculatedAt });
            entity.HasOne(x => x.Scheme).WithMany().HasForeignKey(x => x.ComprehensiveAssessmentSchemeId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.AcademicTerm).WithMany().HasForeignKey(x => x.AcademicTermId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.College).WithMany().HasForeignKey(x => x.CollegeId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.CreatedByUser).WithMany().HasForeignKey(x => x.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ComprehensiveAssessmentScheduleNode>(entity =>
        {
            entity.Property(x => x.Note).HasMaxLength(500);
            entity.HasIndex(x => new { x.ComprehensiveAssessmentBatchId, x.NodeType }).IsUnique();
            entity.HasIndex(x => new { x.Status, x.ScheduledAt });
            entity.HasOne(x => x.Batch).WithMany(x => x.ScheduleNodes)
                .HasForeignKey(x => x.ComprehensiveAssessmentBatchId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<ComprehensiveAssessmentDimensionLock>(entity =>
        {
            entity.Property(x => x.LastError).HasMaxLength(2000);
            entity.Property(x => x.UnlockReason).HasMaxLength(500);
            entity.HasIndex(x => new { x.ComprehensiveAssessmentBatchId, x.ComprehensiveAssessmentDimensionId }).IsUnique();
            entity.HasIndex(x => new { x.Status, x.PlannedLockAt });
            entity.HasOne(x => x.Batch).WithMany(x => x.DimensionLocks)
                .HasForeignKey(x => x.ComprehensiveAssessmentBatchId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Dimension).WithMany()
                .HasForeignKey(x => x.ComprehensiveAssessmentDimensionId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ComprehensiveAssessmentDimensionSnapshot>(entity =>
        {
            entity.Property(x => x.RawScore).HasPrecision(7, 2);
            entity.Property(x => x.Explanation).HasMaxLength(1000);
            entity.Property(x => x.SourceSnapshotJson).HasColumnType("longtext");
            entity.HasIndex(x => new { x.ComprehensiveAssessmentDimensionLockId, x.StudentId, x.Version }).IsUnique();
            entity.HasOne(x => x.DimensionLock).WithMany(x => x.Snapshots)
                .HasForeignKey(x => x.ComprehensiveAssessmentDimensionLockId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ComprehensiveAssessmentLiveResult>(entity =>
        {
            entity.Property(x => x.EstimatedTotalScore).HasPrecision(8, 2);
            entity.HasIndex(x => new { x.ComprehensiveAssessmentBatchId, x.StudentId }).IsUnique();
            entity.HasOne(x => x.Batch).WithMany(x => x.LiveResults)
                .HasForeignKey(x => x.ComprehensiveAssessmentBatchId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ComprehensiveAssessmentLiveResultDetail>(entity =>
        {
            entity.Property(x => x.RawScore).HasPrecision(7, 2);
            entity.Property(x => x.WeightedScore).HasPrecision(8, 2);
            entity.Property(x => x.Explanation).HasMaxLength(1000);
            entity.Property(x => x.SourceSnapshotJson).HasColumnType("longtext");
            entity.HasIndex(x => new { x.ComprehensiveAssessmentLiveResultId, x.ComprehensiveAssessmentDimensionId }).IsUnique();
            entity.HasOne(x => x.Result).WithMany(x => x.Details)
                .HasForeignKey(x => x.ComprehensiveAssessmentLiveResultId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Dimension).WithMany().HasForeignKey(x => x.ComprehensiveAssessmentDimensionId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ComprehensiveAssessmentDeclaration>(entity =>
        {
            entity.Property(x => x.Status).IsConcurrencyToken();
            entity.Property(x => x.UpdatedAt).IsConcurrencyToken();
            entity.Property(x => x.Title).HasMaxLength(200);
            entity.Property(x => x.Category).HasMaxLength(100);
            entity.Property(x => x.Level).HasMaxLength(100);
            entity.Property(x => x.EvidenceDescription).HasMaxLength(1000);
            entity.Property(x => x.EvidenceUrl).HasMaxLength(500);
            entity.Property(x => x.ClaimedScore).HasPrecision(7, 2);
            entity.Property(x => x.ApprovedScore).HasPrecision(7, 2);
            entity.Property(x => x.CounselorComment).HasMaxLength(500);
            entity.Property(x => x.CollegeComment).HasMaxLength(500);
            entity.HasIndex(x => new { x.ComprehensiveAssessmentBatchId, x.StudentId, x.Status });
            entity.HasIndex(x => new { x.StudentId, x.OccurredOn });
            entity.HasOne(x => x.Batch).WithMany(x => x.Declarations)
                .HasForeignKey(x => x.ComprehensiveAssessmentBatchId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Dimension).WithMany().HasForeignKey(x => x.ComprehensiveAssessmentDimensionId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Rule).WithMany().HasForeignKey(x => x.ComprehensiveAssessmentRuleId)
                .OnDelete(DeleteBehavior.SetNull);
        });
        builder.Entity<ComprehensiveAssessmentResult>(entity =>
        {
            entity.Property(x => x.TotalScore).HasPrecision(8, 2);
            entity.HasIndex(x => new { x.ComprehensiveAssessmentBatchId, x.StudentId }).IsUnique();
            entity.HasIndex(x => new { x.ComprehensiveAssessmentBatchId, x.ClassRank });
            entity.HasOne(x => x.Batch).WithMany(x => x.Results)
                .HasForeignKey(x => x.ComprehensiveAssessmentBatchId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ComprehensiveAssessmentResultDetail>(entity =>
        {
            entity.Property(x => x.RawScore).HasPrecision(8, 2);
            entity.Property(x => x.WeightedScore).HasPrecision(8, 2);
            entity.Property(x => x.Explanation).HasMaxLength(1000);
            entity.Property(x => x.SourceSnapshotJson).HasColumnType("longtext");
            entity.HasIndex(x => new { x.ComprehensiveAssessmentResultId, x.ComprehensiveAssessmentDimensionId }).IsUnique();
            entity.HasOne(x => x.Result).WithMany(x => x.Details)
                .HasForeignKey(x => x.ComprehensiveAssessmentResultId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Dimension).WithMany().HasForeignKey(x => x.ComprehensiveAssessmentDimensionId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<ComprehensiveAssessmentAppeal>(entity =>
        {
            entity.Property(x => x.Reason).HasMaxLength(1000);
            entity.Property(x => x.ReviewComment).HasMaxLength(500);
            entity.HasIndex(x => new { x.ComprehensiveAssessmentBatchId, x.StudentId, x.Status });
            entity.HasOne(x => x.Batch).WithMany().HasForeignKey(x => x.ComprehensiveAssessmentBatchId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.ResultDetail).WithMany().HasForeignKey(x => x.ComprehensiveAssessmentResultDetailId)
                .OnDelete(DeleteBehavior.SetNull);
        });
        builder.Entity<ComprehensiveAssessmentPublication>(entity =>
        {
            entity.Property(x => x.Note).HasMaxLength(500);
            entity.HasIndex(x => new { x.ComprehensiveAssessmentBatchId, x.Version }).IsUnique();
            entity.HasOne(x => x.Batch).WithMany(x => x.Publications)
                .HasForeignKey(x => x.ComprehensiveAssessmentBatchId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.PublishedByUser).WithMany().HasForeignKey(x => x.PublishedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<WarningRule>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(100);
            entity.Property(x => x.Threshold).HasPrecision(7, 2);
            entity.Property(x => x.Description).HasMaxLength(300);
            entity.HasIndex(x => new { x.AcademicTermId, x.Type }).IsUnique();
            entity.HasOne(x => x.AcademicTerm).WithMany()
                .HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<WarningRecord>(entity =>
        {
            entity.Property(x => x.TriggerValue).HasPrecision(7, 2);
            entity.Property(x => x.Detail).HasMaxLength(1000);
            entity.Property(x => x.AcknowledgeComment).HasMaxLength(300);
            entity.HasIndex(x => new { x.StudentId, x.AcademicTermId, x.Type }).IsUnique();
            entity.HasIndex(x => x.Status);
            entity.HasOne(x => x.Student).WithMany()
                .HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CampusRegistrationProject>(entity =>
        {
            entity.Property(x => x.Code).HasMaxLength(40);
            entity.Property(x => x.Name).HasMaxLength(120);
            entity.Property(x => x.Description).HasMaxLength(2000);
            entity.Property(x => x.FeeAmount).HasPrecision(10, 2);
            entity.Property(x => x.ContactName).HasMaxLength(50);
            entity.Property(x => x.ContactPhone).HasMaxLength(30);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => x.Code).IsUnique();
            entity.HasIndex(x => new { x.CollegeId, x.Status, x.RegistrationEndsAt });
            entity.HasOne(x => x.College).WithMany().HasForeignKey(x => x.CollegeId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(x => x.CreatedByUser).WithMany().HasForeignKey(x => x.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CampusRegistrationApplication>(entity =>
        {
            entity.Property(x => x.ApplicantNote).HasMaxLength(1000);
            entity.Property(x => x.ReviewComment).HasMaxLength(500);
            entity.HasIndex(x => new { x.ProjectId, x.StudentId }).IsUnique();
            entity.HasIndex(x => new { x.ProjectId, x.Status, x.CreatedAt });
            entity.HasOne(x => x.Project).WithMany(x => x.Applications).HasForeignKey(x => x.ProjectId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.ReviewedByUser).WithMany().HasForeignKey(x => x.ReviewedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<CampusPaymentOrder>(entity =>
        {
            entity.Property(x => x.OrderNumber).HasMaxLength(40);
            entity.Property(x => x.Amount).HasPrecision(10, 2);
            entity.Property(x => x.ReferenceNumber).HasMaxLength(100);
            entity.Property(x => x.Note).HasMaxLength(500);
            entity.HasIndex(x => x.OrderNumber).IsUnique();
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasOne(x => x.Application).WithOne(x => x.PaymentOrder).HasForeignKey<CampusPaymentOrder>(x => x.ApplicationId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.ConfirmedByUser).WithMany().HasForeignKey(x => x.ConfirmedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<CampusWalletAccount>(entity =>
        {
            entity.Property(x => x.Balance).HasPrecision(10, 2).IsConcurrencyToken();
            entity.HasIndex(x => x.StudentId).IsUnique();
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CampusWalletTransaction>(entity =>
        {
            entity.Property(x => x.Amount).HasPrecision(10, 2);
            entity.Property(x => x.BalanceAfter).HasPrecision(10, 2);
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.HasIndex(x => new { x.WalletAccountId, x.CreatedAt });
            entity.HasIndex(x => x.PaymentOrderId).IsUnique();
            entity.HasOne(x => x.WalletAccount).WithMany(x => x.Transactions).HasForeignKey(x => x.WalletAccountId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.PaymentOrder).WithMany().HasForeignKey(x => x.PaymentOrderId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.OperatedByUser).WithMany().HasForeignKey(x => x.OperatedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<FeeCatalogItem>(entity => { entity.Property(x => x.Name).HasMaxLength(100); entity.Property(x => x.Description).HasMaxLength(500); entity.Property(x => x.PresetAmountsJson).HasMaxLength(2000); });
        builder.Entity<FeeCatalogPayment>(entity => { entity.Property(x => x.ItemName).HasMaxLength(100); entity.Property(x => x.Amount).HasPrecision(10, 2); entity.HasIndex(x => new { x.StudentId, x.RequestId }).IsUnique(); entity.HasIndex(x => new { x.StudentId, x.CreatedAt }); entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict); entity.HasOne(x => x.FeeCatalogItem).WithMany().HasForeignKey(x => x.FeeCatalogItemId).OnDelete(DeleteBehavior.Restrict); });
        builder.Entity<TuitionTermSetting>(entity => { entity.Property(x => x.CreditUnitPrice).HasPrecision(10, 2); entity.HasIndex(x => x.AcademicTermId).IsUnique(); entity.HasOne(x => x.AcademicTerm).WithMany().HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict); });
        builder.Entity<TuitionBill>(entity => { entity.Property(x => x.BaseTuition).HasPrecision(10, 2); entity.Property(x => x.AccommodationFee).HasPrecision(10, 2); entity.Property(x => x.CreditCount).HasPrecision(8, 2); entity.Property(x => x.CreditFee).HasPrecision(10, 2); entity.Property(x => x.ReconciliationAdjustment).HasPrecision(10, 2); entity.Property(x => x.BasePaid).HasPrecision(10, 2); entity.Property(x => x.AccommodationPaid).HasPrecision(10, 2); entity.Property(x => x.CreditPaid).HasPrecision(10, 2); entity.Property(x => x.AdjustmentPaid).HasPrecision(10, 2); entity.HasIndex(x => new { x.AcademicTermId, x.StudentId }).IsUnique(); entity.HasOne(x => x.AcademicTerm).WithMany().HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict); entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict); });
        builder.Entity<TuitionCreditSnapshot>(entity =>
        {
            entity.Property(x => x.CreditCount).HasPrecision(8, 2);
            entity.Property(x => x.CreditFee).HasPrecision(10, 2);
            entity.Property(x => x.CreditUnitPrice).HasPrecision(10, 2);
            entity.Property(x => x.CoursesJson).HasColumnType("longtext");
            entity.HasIndex(x => new { x.TuitionBillId, x.CalculatedAt });
            entity.HasOne(x => x.TuitionBill).WithMany().HasForeignKey(x => x.TuitionBillId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<TuitionPayment>(entity => { entity.Property(x => x.Amount).HasPrecision(10, 2); entity.Property(x => x.ReferenceNumber).HasMaxLength(100); entity.HasIndex(x => new { x.TuitionBillId, x.Item, x.CreatedAt }); entity.HasOne(x => x.TuitionBill).WithMany(x => x.Payments).HasForeignKey(x => x.TuitionBillId).OnDelete(DeleteBehavior.Cascade); });
        builder.Entity<AcademicRiskCase>(entity =>
        {
            entity.HasIndex(x => x.WarningRecordId).IsUnique();
            entity.HasIndex(x => new { x.AssignedCounselorUserId, x.Status, x.FollowUpDueDate });
            entity.HasIndex(x => new { x.StudentId, x.Status });
            entity.HasOne(x => x.WarningRecord).WithOne(x => x.RiskCase)
                .HasForeignKey<AcademicRiskCase>(x => x.WarningRecordId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.AssignedCounselorUser).WithMany().HasForeignKey(x => x.AssignedCounselorUserId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<AcademicRiskCaseEntry>(entity =>
        {
            entity.Property(x => x.Content).HasMaxLength(2000);
            entity.HasIndex(x => new { x.AcademicRiskCaseId, x.OccurredAt });
            entity.HasOne(x => x.AcademicRiskCase).WithMany(x => x.Entries)
                .HasForeignKey(x => x.AcademicRiskCaseId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.RecordedByUser).WithMany().HasForeignKey(x => x.RecordedByUserId).OnDelete(DeleteBehavior.Restrict);
        });

        // ── Evaluation ──
        builder.Entity<EvaluationSetup>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(120);
            entity.HasIndex(x => new { x.AcademicTermId, x.Status });
            entity.HasOne(x => x.AcademicTerm).WithMany()
                .HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<EvaluationDimension>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(60);
            entity.HasIndex(x => new { x.EvaluationSetupId, x.SortOrder });
            entity.HasOne(x => x.EvaluationSetup).WithMany(x => x.Dimensions)
                .HasForeignKey(x => x.EvaluationSetupId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<EvaluationRecord>(entity =>
        {
            entity.HasIndex(x => new { x.EvaluationSetupId, x.StudentId, x.TeachingTaskId }).IsUnique();
            entity.HasOne(x => x.EvaluationSetup).WithMany(x => x.Records)
                .HasForeignKey(x => x.EvaluationSetupId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Student).WithMany()
                .HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.TeachingTask).WithMany()
                .HasForeignKey(x => x.TeachingTaskId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<EvaluationScore>(entity =>
        {
            entity.HasKey(x => new { x.EvaluationRecordId, x.EvaluationDimensionId });
            entity.HasOne(x => x.EvaluationRecord).WithMany(x => x.Scores)
                .HasForeignKey(x => x.EvaluationRecordId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.EvaluationDimension).WithMany(x => x.Scores)
                .HasForeignKey(x => x.EvaluationDimensionId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<StudentLeave>(entity =>
        {
            entity.Property(x => x.Reason).HasMaxLength(500).IsRequired();
            entity.Property(x => x.ReviewComment).HasMaxLength(500);
            entity.HasIndex(x => new { x.StudentId, x.CreatedAt });
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CourseSubstitution>(entity =>
        {
            entity.Property(x => x.ReviewerRoleSnapshot).HasMaxLength(32);
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.Property(x => x.ReviewComment).HasMaxLength(500);
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasIndex(x => new { x.StudentId, x.OriginalCourseId }).IsUnique();
            entity.HasOne(x => x.Student).WithMany()
                .HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.OriginalCourse).WithMany()
                .HasForeignKey(x => x.OriginalCourseId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.SubstituteCourse).WithMany()
                .HasForeignKey(x => x.SubstituteCourseId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.CourseEquivalencyRule).WithMany()
                .HasForeignKey(x => x.CourseEquivalencyRuleId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<ApprovalRouteSetting>(entity =>
        {
            entity.Property(x => x.Type).HasMaxLength(40).IsRequired();
            entity.Property(x => x.ReviewerRole).HasMaxLength(32).IsRequired();
            entity.HasIndex(x => x.Type).IsUnique();
        });

        builder.Entity<ApprovalArchiveSetting>(entity =>
        {
            entity.Property(x => x.ApprovalType).HasMaxLength(64).IsRequired();
            entity.Property(x => x.DepartmentsJson).HasMaxLength(2000).IsRequired();
            entity.HasIndex(x => x.ApprovalType).IsUnique();
        });

        builder.Entity<ApprovalApplicationWindow>(entity =>
        {
            entity.Property(x => x.ApprovalType).HasMaxLength(64).IsRequired();
            entity.HasIndex(x => x.ApprovalType).IsUnique();
        });

        builder.Entity<ApprovalAttachmentPolicy>(entity =>
        {
            entity.Property(x => x.ApprovalType).HasMaxLength(64).IsRequired();
            entity.Property(x => x.AllowedExtensions).HasMaxLength(500).IsRequired();
            entity.HasIndex(x => x.ApprovalType).IsUnique();
        });

        builder.Entity<ApprovalAttachment>(entity =>
        {
            entity.Property(x => x.ApprovalType).HasMaxLength(64).IsRequired();
            entity.Property(x => x.FileName).HasMaxLength(255).IsRequired();
            entity.Property(x => x.StorageProvider).HasMaxLength(16).IsRequired();
            entity.Property(x => x.StorageKey).HasMaxLength(80).IsRequired();
            entity.HasIndex(x => new { x.ApprovalType, x.ApprovalId });
        });

        builder.Entity<ApprovalAttachmentStorageSetting>(entity =>
        {
            entity.Property(x => x.Provider).HasMaxLength(16).IsRequired();
        });

        builder.Entity<ClassroomEquipment>(entity =>
        {
            entity.Property(x => x.Name).HasMaxLength(80);
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new { x.ClassroomId, x.IsAvailable });
            entity.HasOne(x => x.Classroom).WithMany().HasForeignKey(x => x.ClassroomId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<ClassroomRepairTicket>(entity =>
        {
            entity.Property(x => x.FaultItem).HasMaxLength(80);
            entity.Property(x => x.Description).HasMaxLength(2000);
            entity.Property(x => x.ReporterName).HasMaxLength(50);
            entity.Property(x => x.ReporterContact).HasMaxLength(100);
            entity.Property(x => x.RepairResult).HasMaxLength(2000);
            entity.HasIndex(x => new { x.ClassroomId, x.Status });
            entity.HasIndex(x => new { x.Status, x.EscalationTeacherNotifiedAt });
            entity.HasOne(x => x.Classroom).WithMany().HasForeignKey(x => x.ClassroomId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.ClassroomEquipment).WithMany().HasForeignKey(x => x.ClassroomEquipmentId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(x => x.ReporterUser).WithMany().HasForeignKey(x => x.ReporterUserId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(x => x.AssignedToUser).WithMany().HasForeignKey(x => x.AssignedToUserId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(x => x.AssignedByUser).WithMany().HasForeignKey(x => x.AssignedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<VenueDisplayAnnouncement>(entity =>
        {
            entity.Property(x => x.Title).HasMaxLength(120);
            entity.Property(x => x.Content).HasMaxLength(1000);
            entity.HasIndex(x => new { x.IsPublished, x.StartsAt, x.EndsAt });
            entity.HasIndex(x => new { x.Scope, x.TargetId, x.IsPublished });
        });

        builder.Entity<GradeAnalyticsComment>(entity =>
        {
            entity.Property(x => x.Content).HasMaxLength(1000);
            entity.HasIndex(x => new { x.CourseId, x.CreatedAt, x.Id });
            entity.HasIndex(x => new { x.ParentCommentId, x.CreatedAt, x.Id });
            entity.HasIndex(x => x.AuthorUserId);
            entity.HasOne<Course>().WithMany()
                .HasForeignKey(x => x.CourseId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(x => x.AuthorUserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<GradeAnalyticsComment>().WithMany()
                .HasForeignKey(x => x.ParentCommentId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<GradeAnalyticsCommentReaction>(entity =>
        {
            entity.HasIndex(x => new { x.CommentId, x.UserId, x.Type }).IsUnique();
            entity.HasOne<GradeAnalyticsComment>().WithMany().HasForeignKey(x => x.CommentId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TeachingObservationEvaluation>(entity =>
        {
            entity.Property(x => x.Source).HasConversion<string>().HasMaxLength(20);
            entity.Property(x => x.Strengths).HasMaxLength(1000);
            entity.Property(x => x.Issues).HasMaxLength(1000);
            entity.Property(x => x.Recommendation).HasMaxLength(1000);
            entity.HasIndex(x => new { x.AcademicTermId, x.TeachingTaskId, x.Source });
            entity.HasIndex(x => new { x.TeachingTaskId, x.EvaluatorUserId, x.Source }).IsUnique();
            entity.HasOne(x => x.AcademicTerm).WithMany().HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.TeachingTask).WithMany().HasForeignKey(x => x.TeachingTaskId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TeachingImprovementPlan>(entity =>
        {
            entity.Property(x => x.ProblemSummary).HasMaxLength(1000);
            entity.Property(x => x.Actions).HasMaxLength(2000);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            entity.HasIndex(x => new { x.AcademicTermId, x.TeacherId, x.Status });
            entity.HasIndex(x => new { x.TeachingTaskId, x.TeacherId }).IsUnique();
            entity.HasOne(x => x.AcademicTerm).WithMany().HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.TeachingTask).WithMany().HasForeignKey(x => x.TeachingTaskId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Teacher).WithMany().HasForeignKey(x => x.TeacherId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<TeachingImprovementReview>(entity =>
        {
            entity.Property(x => x.Comment).HasMaxLength(1000);
            entity.HasIndex(x => new { x.TeachingImprovementPlanId, x.ReviewedAt });
            entity.HasOne(x => x.TeachingImprovementPlan).WithMany(x => x.Reviews)
                .HasForeignKey(x => x.TeachingImprovementPlanId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<CourseEnrollment>(entity =>
        {
            entity.Property(x => x.WaitlistResolutionReason).HasMaxLength(500);
        });
        builder.Entity<CourseEquivalencyRule>(entity =>
        {
            entity.Property(x => x.Notes).HasMaxLength(500);
            entity.HasIndex(x => new { x.OriginalCourseId, x.SubstituteCourseId, x.MajorId, x.EffectiveGrade }).IsUnique();
            entity.HasIndex(x => new { x.IsEnabled, x.OriginalCourseId });
            entity.HasOne(x => x.OriginalCourse).WithMany()
                .HasForeignKey(x => x.OriginalCourseId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.SubstituteCourse).WithMany()
                .HasForeignKey(x => x.SubstituteCourseId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Major).WithMany()
                .HasForeignKey(x => x.MajorId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<CourseAdjustment>(entity =>
        {
            entity.Property(x => x.Reason).HasMaxLength(500);
            entity.Property(x => x.ReviewComment).HasMaxLength(500);
            entity.HasIndex(x => new { x.TeachingTaskId, x.Status });
            entity.HasIndex(x => x.ApplicantUserId);
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasIndex(x => new { x.SourceScheduleEntryId, x.SourceWeek });
            entity.HasOne(x => x.TeachingTask).WithMany()
                .HasForeignKey(x => x.TeachingTaskId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.Classroom).WithMany()
                .HasForeignKey(x => x.ClassroomId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(x => x.SubstituteTeacher).WithMany()
                .HasForeignKey(x => x.SubstituteTeacherId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<GraduationRetakeGradeReminder>(entity =>
        {
            entity.HasKey(x => x.GraduationAuditBatchId);
            entity.HasIndex(x => new { x.ProcessedAt, x.SendAt });
            entity.HasOne(x => x.GraduationAuditBatch).WithOne()
                .HasForeignKey<GraduationRetakeGradeReminder>(x => x.GraduationAuditBatchId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.AcademicTerm).WithMany()
                .HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<Notification>(entity =>
        {
            entity.Property(x => x.Title).HasMaxLength(200);
            entity.Property(x => x.Content).HasColumnType("longtext");
            entity.Property(x => x.LinkUrl).HasMaxLength(300);
            // Each inbox query starts with its recipient.  Keep the selected
            // sort fields in the index so large inboxes do not need a filesort.
            entity.HasIndex(x => new { x.UserId, x.CreatedAt, x.Id });
            entity.HasIndex(x => new { x.UserId, x.IsRead, x.CreatedAt, x.Id });
            entity.HasIndex(x => new { x.UserId, x.Category, x.CreatedAt, x.Id });
            entity.HasIndex(x => x.MessageDispatchId);
            entity.HasIndex(x => x.CreatedAt);
            entity.HasIndex(x => new { x.ExternalDeliveryPlannedAt, x.CreatedAt });
            entity.HasOne(x => x.MessageDispatch)
                .WithMany(x => x.Notifications)
                .HasForeignKey(x => x.MessageDispatchId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<NotificationTranslation>(entity =>
        {
            entity.ToTable("NotificationTranslations");
            entity.HasKey(x => new { x.NotificationId, x.Culture });
            entity.Property(x => x.Culture).HasMaxLength(20);
            entity.Property(x => x.Title).HasColumnType("text");
            entity.Property(x => x.Content).HasColumnType("longtext");
            entity.HasOne<Notification>().WithMany(x => x.Translations)
                .HasForeignKey(x => x.NotificationId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<NotificationPreference>(entity =>
        {
            entity.Property(x => x.TimeZoneId).HasMaxLength(100);
            entity.Property(x => x.DeliveryCulture).HasMaxLength(20);
            entity.HasIndex(x => x.UserId).IsUnique();
            entity.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<WebPushSubscription>(entity =>
        {
            entity.Property(x => x.Endpoint).HasColumnType("text");
            entity.Property(x => x.EndpointHash).HasMaxLength(64);
            entity.Property(x => x.P256dh).HasMaxLength(200);
            entity.Property(x => x.Auth).HasMaxLength(100);
            entity.Property(x => x.UserAgent).HasMaxLength(500);
            entity.HasIndex(x => x.EndpointHash).IsUnique();
            entity.HasIndex(x => new { x.UserId, x.LastSeenAt });
            entity.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<NotificationDelivery>(entity =>
        {
            entity.Property(x => x.TargetKey).HasMaxLength(64);
            entity.Property(x => x.ProviderMessageId).HasMaxLength(300);
            entity.Property(x => x.LastError).HasMaxLength(2000);
            entity.HasIndex(x => new { x.NotificationId, x.Channel, x.TargetKey })
                .IsUnique();
            entity.HasIndex(x => new { x.State, x.NextAttemptAt });
            entity.HasIndex(x => new { x.UserId, x.CreatedAt, x.Id });
            entity.HasOne(x => x.Notification).WithMany(x => x.Deliveries)
                .HasForeignKey(x => x.NotificationId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.WebPushSubscription).WithMany(x => x.Deliveries)
                .HasForeignKey(x => x.WebPushSubscriptionId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        builder.Entity<DataImportBatch>(entity =>
        {
            entity.Property(x => x.Module).HasMaxLength(80);
            entity.Property(x => x.Target).HasMaxLength(120);
            entity.Property(x => x.FileName).HasMaxLength(255);
            entity.Property(x => x.FileSha256).HasMaxLength(64);
            entity.Property(x => x.ErrorJson).HasColumnType("longtext");
            entity.HasIndex(x => new { x.CreatedAt, x.Id });
            entity.HasIndex(x => new { x.Status, x.CreatedAt });
            entity.HasIndex(x => new { x.CollegeId, x.CreatedAt });
            entity.HasIndex(x => new { x.CreatedByUserId, x.CreatedAt });
            entity.HasOne<ApplicationUser>().WithMany()
                .HasForeignKey(x => x.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<College>().WithMany()
                .HasForeignKey(x => x.CollegeId).OnDelete(DeleteBehavior.SetNull);
        });

        builder.Entity<AcademicCalendarEvent>(entity =>
        {
            entity.Property(x => x.Title).HasMaxLength(120);
            entity.Property(x => x.Description).HasMaxLength(1000);
            entity.Property(x => x.AudienceRoles).HasMaxLength(300);
            entity.HasIndex(x => new { x.AcademicTermId, x.StartsOn });
            entity.HasIndex(x => new { x.AcademicTermId, x.Source, x.SourceYear, x.StartsOn });
            entity.HasIndex(x => new { x.IsEnabled, x.StartsOn });
            entity.HasOne(x => x.AcademicTerm).WithMany()
                .HasForeignKey(x => x.AcademicTermId).OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<MessageDispatch>(entity =>
        {
            entity.Property(x => x.SenderName).HasMaxLength(100);
            entity.Property(x => x.Title).HasMaxLength(200);
            entity.Property(x => x.Content).HasColumnType("longtext");
            entity.Property(x => x.AudienceName).HasMaxLength(200);
            entity.Property(x => x.LinkUrl).HasMaxLength(300);
            entity.HasIndex(x => new { x.SenderUserId, x.CreatedAt });
        });

        builder.Entity<AuditLog>(entity =>
        {
            entity.Property(x => x.Method).HasMaxLength(10);
            entity.Property(x => x.Path).HasMaxLength(300);
            entity.Property(x => x.UserName).HasMaxLength(100);
            entity.Property(x => x.IpAddress).HasMaxLength(64);
            entity.Property(x => x.RequestId).HasMaxLength(100);
            entity.Property(x => x.UserAgent).HasMaxLength(500);
            entity.Property(x => x.ErrorType).HasMaxLength(200);
            entity.HasIndex(x => new { x.CreatedAt, x.Id });
            entity.HasIndex(x => new { x.StatusCode, x.CreatedAt });
            entity.HasIndex(x => new { x.Method, x.CreatedAt });
            entity.HasIndex(x => new { x.UserId, x.CreatedAt });
        });

        builder.Entity<BackgroundJobOutboxMessage>(entity =>
        {
            entity.Property(x => x.LastError).HasMaxLength(2000);
            entity.HasIndex(x => new { x.JobKind, x.JobId }).IsUnique();
            entity.HasIndex(x => new { x.State, x.CreatedAt });
            entity.HasIndex(x => new { x.State, x.CompletedAt });
            entity.HasIndex(x => x.LeaseExpiresAt);
        });

        builder.Entity<AppUpdateRelease>(entity =>
        {
            entity.Property(x => x.Platform)
                .HasConversion<string>()
                .HasMaxLength(20);
            entity.Property(x => x.Channel)
                .HasConversion<string>()
                .HasMaxLength(20);
            entity.Property(x => x.Status)
                .HasConversion<string>()
                .HasMaxLength(20);
            entity.Property(x => x.Version).HasMaxLength(40);
            entity.Property(x => x.NativeVersion).HasMaxLength(40);
            entity.Property(x => x.ReleaseNotes).HasMaxLength(1000);
            entity.Property(x => x.FileName).HasMaxLength(180);
            entity.Property(x => x.Sha256).HasMaxLength(64);
            entity.Property(x => x.BundleContent).HasColumnType("longblob");
            entity.Property(x => x.CreatedByUserName).HasMaxLength(100);
            entity.Property(x => x.PublishedByUserName).HasMaxLength(100);
            entity.HasIndex(x => new
            {
                x.Platform,
                x.Channel,
                x.NativeVersion,
                x.Version
            }).IsUnique();
            entity.HasIndex(x => new
            {
                x.Platform,
                x.Channel,
                x.NativeVersion,
                x.Status
            });
            entity.HasIndex(x => x.CreatedAt);
        });

        builder.Entity<SystemFeatureSetting>(entity =>
        {
            entity.Property(x => x.Key).HasMaxLength(100);
            entity.HasIndex(x => x.Key).IsUnique();
        });

        builder.Entity<PluginInstallation>(entity =>
        {
            entity.Property(x => x.PluginId).HasMaxLength(100);
            entity.Property(x => x.InstalledVersion).HasMaxLength(32);
            entity.Property(x => x.ChangedByUserId).HasMaxLength(450);
            entity.HasIndex(x => x.PluginId).IsUnique();
        });

        builder.Entity<PluginPackageRelease>(entity =>
        {
            entity.Property(x => x.PluginId).HasMaxLength(100);
            entity.Property(x => x.Name).HasMaxLength(160);
            entity.Property(x => x.Description).HasMaxLength(1000);
            entity.Property(x => x.Category).HasMaxLength(80);
            entity.Property(x => x.Version).HasMaxLength(40);
            entity.Property(x => x.PublisherId).HasMaxLength(100);
            entity.Property(x => x.HostApiVersion).HasMaxLength(20);
            entity.Property(x => x.Sha256).HasMaxLength(64);
            entity.Property(x => x.ManifestJson).HasColumnType("longtext");
            entity.Property(x => x.PackageContent).HasColumnType("longblob");
            entity.Property(x => x.Signature).HasColumnType("longblob");
            entity.Property(x => x.CreatedByUserId).HasMaxLength(450);
            entity.Property(x => x.FailureMessage).HasMaxLength(1000);
            entity.HasIndex(x => new { x.PluginId, x.Version }).IsUnique();
            entity.HasIndex(x => new { x.PluginId, x.Status });
        });

        builder.Entity<PluginMigrationHistory>(entity =>
        {
            entity.Property(x => x.PluginId).HasMaxLength(100);
            entity.Property(x => x.MigrationId).HasMaxLength(120);
            entity.HasIndex(x => new { x.PluginId, x.MigrationId }).IsUnique();
        });

        builder.Entity<CourseGradeStatisticsRefreshSetting>(entity =>
        {
            entity.Property(x => x.Key).HasMaxLength(50);
            entity.HasIndex(x => x.Key).IsUnique();
        });

        builder.Entity<OfficialDocument>(entity =>
        {
            entity.Property(x => x.DocumentNumber).HasMaxLength(50);
            entity.Property(x => x.VerificationCodeHash).HasMaxLength(64);
            entity.Property(x => x.Purpose).HasMaxLength(200);
            entity.Property(x => x.SnapshotJson).HasColumnType("longtext");
            entity.Property(x => x.PdfContent).HasColumnType("longblob");
            entity.Property(x => x.PdfSha256).HasMaxLength(64);
            entity.Property(x => x.InvalidationReason).HasMaxLength(500);
            entity.HasIndex(x => x.DocumentNumber).IsUnique();
            entity.HasIndex(x => x.VerificationCodeHash).IsUnique();
            entity.HasIndex(x => new { x.StudentId, x.IssuedAt });
            entity.HasIndex(x => new { x.Status, x.IssuedAt });
            entity.HasOne(x => x.Student)
                .WithMany()
                .HasForeignKey(x => x.StudentId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.IssuedByUser)
                .WithMany()
                .HasForeignKey(x => x.IssuedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(x => x.InvalidatedByUser)
                .WithMany()
                .HasForeignKey(x => x.InvalidatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(x => x.ReissuedFromDocumentId).IsUnique();
            entity.HasOne(x => x.ReissuedFromDocument)
                .WithMany()
                .HasForeignKey(x => x.ReissuedFromDocumentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        builder.Entity<OfficialDocumentDownload>(entity =>
        {
            entity.Property(x => x.IpAddress).HasMaxLength(64);
            entity.Property(x => x.UserAgent).HasMaxLength(500);
            entity.HasIndex(x => new { x.OfficialDocumentId, x.CreatedAt });
            entity.HasIndex(x => new { x.DownloadedByUserId, x.CreatedAt });
            entity.HasOne(x => x.OfficialDocument)
                .WithMany(x => x.Downloads)
                .HasForeignKey(x => x.OfficialDocumentId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(x => x.DownloadedByUser)
                .WithMany()
                .HasForeignKey(x => x.DownloadedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });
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
