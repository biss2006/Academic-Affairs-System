using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class UnifiedArchiving : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "Teachers",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "Teachers",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ArchivedByUserId",
                table: "Teachers",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsArchived",
                table: "Teachers",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "Students",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "Students",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ArchivedByUserId",
                table: "Students",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsArchived",
                table: "Students",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "GradeSheets",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "GradeSheets",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ArchivedByUserId",
                table: "GradeSheets",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsArchived",
                table: "GradeSheets",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "Courses",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ArchivedAt",
                table: "Courses",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ArchivedByUserId",
                table: "Courses",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsArchived",
                table: "Courses",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "ArchiveReason",
                table: "AcademicTerms",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ArchivedByUserId",
                table: "AcademicTerms",
                type: "char(36)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ArchiveEvents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Kind = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    EntityId = table.Column<Guid>(type: "char(36)", nullable: false),
                    IsArchived = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    ActorUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ActorName = table.Column<string>(type: "varchar(256)", maxLength: 256, nullable: true),
                    Reason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArchiveEvents", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_Teachers_IsArchived",
                table: "Teachers",
                column: "IsArchived");

            migrationBuilder.CreateIndex(
                name: "IX_Students_IsArchived",
                table: "Students",
                column: "IsArchived");

            migrationBuilder.CreateIndex(
                name: "IX_GradeSheets_IsArchived",
                table: "GradeSheets",
                column: "IsArchived");

            migrationBuilder.CreateIndex(
                name: "IX_Courses_IsArchived",
                table: "Courses",
                column: "IsArchived");

            migrationBuilder.CreateIndex(
                name: "IX_ArchiveEvents_Kind_EntityId_CreatedAt",
                table: "ArchiveEvents",
                columns: new[] { "Kind", "EntityId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ArchiveEvents");

            migrationBuilder.DropIndex(
                name: "IX_Teachers_IsArchived",
                table: "Teachers");

            migrationBuilder.DropIndex(
                name: "IX_Students_IsArchived",
                table: "Students");

            migrationBuilder.DropIndex(
                name: "IX_GradeSheets_IsArchived",
                table: "GradeSheets");

            migrationBuilder.DropIndex(
                name: "IX_Courses_IsArchived",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "Teachers");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "Teachers");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "Teachers");

            migrationBuilder.DropColumn(
                name: "IsArchived",
                table: "Teachers");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "Students");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "Students");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "Students");

            migrationBuilder.DropColumn(
                name: "IsArchived",
                table: "Students");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "GradeSheets");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "GradeSheets");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "GradeSheets");

            migrationBuilder.DropColumn(
                name: "IsArchived",
                table: "GradeSheets");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "ArchivedAt",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "IsArchived",
                table: "Courses");

            migrationBuilder.DropColumn(
                name: "ArchiveReason",
                table: "AcademicTerms");

            migrationBuilder.DropColumn(
                name: "ArchivedByUserId",
                table: "AcademicTerms");
        }
    }
}
