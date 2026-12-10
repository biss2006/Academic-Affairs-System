using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261210090041_GraduationTheses : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GraduationThesisBatches",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                Name = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false),
                GraduationYear = table.Column<int>(type: "int", nullable: false),
                AcademicTermId = table.Column<Guid>(type: "char(36)", nullable: false),
                CollegeId = table.Column<Guid>(type: "char(36)", nullable: false),
                ProposalDeadline = table.Column<DateTime>(type: "date", nullable: false),
                IsOpen = table.Column<bool>(type: "tinyint(1)", nullable: false),
                Revision = table.Column<Guid>(type: "char(36)", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GraduationThesisBatches", x => x.Id);
                table.ForeignKey(
                    name: "FK_GraduationThesisBatches_AcademicTerms_AcademicTermId",
                    column: x => x.AcademicTermId,
                    principalTable: "AcademicTerms",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_GraduationThesisBatches_Colleges_CollegeId",
                    column: x => x.CollegeId,
                    principalTable: "Colleges",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateTable(
            name: "GraduationThesisProjects",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                BatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                GraduationYear = table.Column<int>(type: "int", nullable: false),
                StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                Title = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                AdvisorId = table.Column<Guid>(type: "char(36)", nullable: true),
                ProposalStatus = table.Column<int>(type: "int", nullable: false),
                Revision = table.Column<Guid>(type: "char(36)", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GraduationThesisProjects", x => x.Id);
                table.ForeignKey(
                    name: "FK_GraduationThesisProjects_GraduationThesisBatches_BatchId",
                    column: x => x.BatchId,
                    principalTable: "GraduationThesisBatches",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_GraduationThesisProjects_Students_StudentId",
                    column: x => x.StudentId,
                    principalTable: "Students",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_GraduationThesisProjects_Teachers_AdvisorId",
                    column: x => x.AdvisorId,
                    principalTable: "Teachers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateTable(
            name: "ThesisAssignmentChanges",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                ProjectId = table.Column<Guid>(type: "char(36)", nullable: false),
                PreviousTitle = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                PreviousAdvisorId = table.Column<Guid>(type: "char(36)", nullable: true),
                Title = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                AdvisorId = table.Column<Guid>(type: "char(36)", nullable: false),
                ChangedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                Reason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ThesisAssignmentChanges", x => x.Id);
                table.ForeignKey(
                    name: "FK_ThesisAssignmentChanges_GraduationThesisProjects_ProjectId",
                    column: x => x.ProjectId,
                    principalTable: "GraduationThesisProjects",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateTable(
            name: "ThesisProposalSubmissions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                ProjectId = table.Column<Guid>(type: "char(36)", nullable: false),
                Version = table.Column<int>(type: "int", nullable: false),
                Title = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                AdvisorId = table.Column<Guid>(type: "char(36)", nullable: false),
                Note = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                Status = table.Column<int>(type: "int", nullable: false),
                ReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                ReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                ReviewNote = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ThesisProposalSubmissions", x => x.Id);
                table.ForeignKey(
                    name: "FK_ThesisProposalSubmissions_GraduationThesisProjects_ProjectId",
                    column: x => x.ProjectId,
                    principalTable: "GraduationThesisProjects",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ThesisProposalSubmissions_Teachers_AdvisorId",
                    column: x => x.AdvisorId,
                    principalTable: "Teachers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_GraduationThesisBatches_AcademicTermId",
            table: "GraduationThesisBatches",
            column: "AcademicTermId");

        migrationBuilder.CreateIndex(
            name: "IX_GraduationThesisBatches_CollegeId_GraduationYear_AcademicTer~",
            table: "GraduationThesisBatches",
            columns: new[] { "CollegeId", "GraduationYear", "AcademicTermId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_GraduationThesisProjects_AdvisorId",
            table: "GraduationThesisProjects",
            column: "AdvisorId");

        migrationBuilder.CreateIndex(
            name: "IX_GraduationThesisProjects_BatchId",
            table: "GraduationThesisProjects",
            column: "BatchId");

        migrationBuilder.CreateIndex(
            name: "IX_GraduationThesisProjects_StudentId_GraduationYear",
            table: "GraduationThesisProjects",
            columns: new[] { "StudentId", "GraduationYear" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ThesisAssignmentChanges_ProjectId",
            table: "ThesisAssignmentChanges",
            column: "ProjectId");

        migrationBuilder.CreateIndex(
            name: "IX_ThesisProposalSubmissions_AdvisorId",
            table: "ThesisProposalSubmissions",
            column: "AdvisorId");

        migrationBuilder.CreateIndex(
            name: "IX_ThesisProposalSubmissions_ProjectId_Version",
            table: "ThesisProposalSubmissions",
            columns: new[] { "ProjectId", "Version" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ThesisAssignmentChanges");

        migrationBuilder.DropTable(
            name: "ThesisProposalSubmissions");

        migrationBuilder.DropTable(
            name: "GraduationThesisProjects");

        migrationBuilder.DropTable(
            name: "GraduationThesisBatches");
    }
}
