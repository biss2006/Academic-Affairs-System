using Jiaowu.Api.Domain.Academic;
using Jiaowu.Api.Domain.Common;
using Jiaowu.Api.Domain.Identity;
using Jiaowu.Api.Domain.System;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Jiaowu.Api.Infrastructure.Persistence;

public sealed partial class AppDbContext
{
    private static void ConfigureCampusAndAcademicWorkflows(ModelBuilder builder)
    {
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
    }
}
