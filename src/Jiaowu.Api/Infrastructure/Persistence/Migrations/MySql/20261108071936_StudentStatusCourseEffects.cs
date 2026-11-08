using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class StudentStatusCourseEffects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AffectedTermId",
                table: "StudentStatusChanges",
                type: "char(36)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "StudentStatusChangeCourseEffects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentStatusChangeId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeachingTaskId = table.Column<Guid>(type: "char(36)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentStatusChangeCourseEffects", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudentStatusChangeCourseEffects_StudentStatusChanges_Studen~",
                        column: x => x.StudentStatusChangeId,
                        principalTable: "StudentStatusChanges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentStatusChangeCourseEffects_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentStatusChangeCourseEffects_TeachingTasks_TeachingTaskId",
                        column: x => x.TeachingTaskId,
                        principalTable: "TeachingTasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_StudentStatusChanges_AffectedTermId",
                table: "StudentStatusChanges",
                column: "AffectedTermId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentStatusChangeCourseEffects_StudentId_TeachingTaskId",
                table: "StudentStatusChangeCourseEffects",
                columns: new[] { "StudentId", "TeachingTaskId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StudentStatusChangeCourseEffects_StudentStatusChangeId",
                table: "StudentStatusChangeCourseEffects",
                column: "StudentStatusChangeId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentStatusChangeCourseEffects_TeachingTaskId",
                table: "StudentStatusChangeCourseEffects",
                column: "TeachingTaskId");

            migrationBuilder.AddForeignKey(
                name: "FK_StudentStatusChanges_AcademicTerms_AffectedTermId",
                table: "StudentStatusChanges",
                column: "AffectedTermId",
                principalTable: "AcademicTerms",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StudentStatusChanges_AcademicTerms_AffectedTermId",
                table: "StudentStatusChanges");

            migrationBuilder.DropTable(
                name: "StudentStatusChangeCourseEffects");

            migrationBuilder.DropIndex(
                name: "IX_StudentStatusChanges_AffectedTermId",
                table: "StudentStatusChanges");

            migrationBuilder.DropColumn(
                name: "AffectedTermId",
                table: "StudentStatusChanges");
        }
    }
}
