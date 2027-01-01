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
    private static void ConfigureExperimentsAndEnrollment(ModelBuilder builder)
    {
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
    }
}
