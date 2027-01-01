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
    private static void ConfigureGradesAndAttendance(ModelBuilder builder)
    {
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
    }
}
