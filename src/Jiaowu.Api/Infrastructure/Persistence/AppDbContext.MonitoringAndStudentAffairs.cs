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
    private static void ConfigureMonitoringAndStudentAffairs(ModelBuilder builder)
    {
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
        builder.Entity<TeachingIssueNote>(entity =>
        {
            entity.Property(x => x.Kind).HasMaxLength(32);
            entity.Property(x => x.Content).HasMaxLength(500);
            entity.HasIndex(x => new { x.TeachingTaskId, x.Kind, x.CreatedAt });
            entity.HasOne<TeachingTask>().WithMany().HasForeignKey(x => x.TeachingTaskId)
                .OnDelete(DeleteBehavior.Restrict);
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
    }
}
