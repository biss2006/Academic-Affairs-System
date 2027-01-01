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
    private static void ConfigureStudentStatusAndGraduation(ModelBuilder builder)
    {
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
    }
}
