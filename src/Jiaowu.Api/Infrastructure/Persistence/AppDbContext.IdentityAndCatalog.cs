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
    private static void ConfigureIdentityAndCatalog(ModelBuilder builder)
    {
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
    }
}
