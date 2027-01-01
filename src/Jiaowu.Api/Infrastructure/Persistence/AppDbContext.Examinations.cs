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
    private static void ConfigureExaminations(ModelBuilder builder)
    {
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
    }
}
