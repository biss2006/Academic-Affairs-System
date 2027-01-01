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
    private static void ConfigureCurriculumAndScheduling(ModelBuilder builder)
    {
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
    }
}
