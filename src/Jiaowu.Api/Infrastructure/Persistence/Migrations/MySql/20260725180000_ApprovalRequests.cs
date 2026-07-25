using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    public partial class ApprovalRequests : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // CourseExemption
            migrationBuilder.CreateTable("CourseExemptions", table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                TeachingTaskId = table.Column<Guid>(type: "char(36)", nullable: false),
                Reason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                ReviewComment = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                SubmittedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                ReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                ReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            }, constraints: table =>
            {
                table.PrimaryKey("PK_CourseExemptions", x => x.Id);
                table.ForeignKey("FK_CourseExemptions_Students", x => x.StudentId, "Students", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_CourseExemptions_TeachingTasks", x => x.TeachingTaskId, "TeachingTasks", "Id", onDelete: ReferentialAction.Restrict);
            });
            migrationBuilder.CreateIndex("IX_CourseExemptions_Status_CreatedAt", "CourseExemptions", new[] { "Status", "CreatedAt" });
            migrationBuilder.CreateIndex("IX_CourseExemptions_StudentId_TeachingTaskId", "CourseExemptions", new[] { "StudentId", "TeachingTaskId" }, unique: true);

            // DeferredExam
            migrationBuilder.CreateTable("DeferredExams", table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                TeachingTaskId = table.Column<Guid>(type: "char(36)", nullable: false),
                Reason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                ReviewComment = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                SubmittedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                ReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                ReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            }, constraints: table =>
            {
                table.PrimaryKey("PK_DeferredExams", x => x.Id);
                table.ForeignKey("FK_DeferredExams_Students", x => x.StudentId, "Students", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_DeferredExams_TeachingTasks", x => x.TeachingTaskId, "TeachingTasks", "Id", onDelete: ReferentialAction.Restrict);
            });
            migrationBuilder.CreateIndex("IX_DeferredExams_Status_CreatedAt", "DeferredExams", new[] { "Status", "CreatedAt" });
            migrationBuilder.CreateIndex("IX_DeferredExams_StudentId_TeachingTaskId", "DeferredExams", new[] { "StudentId", "TeachingTaskId" }, unique: true);

            // GradeModification
            migrationBuilder.CreateTable("GradeModifications", table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                GradeRecordId = table.Column<Guid>(type: "char(36)", nullable: false),
                CurrentScore = table.Column<decimal>(type: "decimal(5,1)", precision: 5, scale: 1, nullable: false),
                RequestedScore = table.Column<decimal>(type: "decimal(5,1)", precision: 5, scale: 1, nullable: false),
                Reason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                ReviewComment = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                ApplicantUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                SubmittedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                CollegeReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                CollegeReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                FinalReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                FinalReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            }, constraints: table =>
            {
                table.PrimaryKey("PK_GradeModifications", x => x.Id);
                table.ForeignKey("FK_GradeModifications_GradeRecords", x => x.GradeRecordId, "GradeRecords", "Id", onDelete: ReferentialAction.Restrict);
            });
            migrationBuilder.CreateIndex("IX_GradeModifications_Status_CreatedAt", "GradeModifications", new[] { "Status", "CreatedAt" });

            // CourseSubstitution
            migrationBuilder.CreateTable("CourseSubstitutions", table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                OriginalCourseId = table.Column<Guid>(type: "char(36)", nullable: false),
                SubstituteCourseId = table.Column<Guid>(type: "char(36)", nullable: false),
                Reason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                ReviewComment = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                SubmittedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                ReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                ReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            }, constraints: table =>
            {
                table.PrimaryKey("PK_CourseSubstitutions", x => x.Id);
                table.ForeignKey("FK_CourseSubstitutions_Students", x => x.StudentId, "Students", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_CourseSubstitutions_OriginalCourse", x => x.OriginalCourseId, "Courses", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_CourseSubstitutions_SubstituteCourse", x => x.SubstituteCourseId, "Courses", "Id", onDelete: ReferentialAction.Restrict);
            });
            migrationBuilder.CreateIndex("IX_CourseSubstitutions_Status_CreatedAt", "CourseSubstitutions", new[] { "Status", "CreatedAt" });
            migrationBuilder.CreateIndex("IX_CourseSubstitutions_StudentId_OriginalCourseId", "CourseSubstitutions", new[] { "StudentId", "OriginalCourseId" }, unique: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable("CourseSubstitutions");
            migrationBuilder.DropTable("GradeModifications");
            migrationBuilder.DropTable("DeferredExams");
            migrationBuilder.DropTable("CourseExemptions");
        }
    }
}
