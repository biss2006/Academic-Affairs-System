using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261211104857_ThesisProcessManagement : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "ManuscriptDeadlineOverride",
            table: "GraduationThesisProjects",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "ProposalDeadlineOverride",
            table: "GraduationThesisProjects",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "ProcessManagementEnabled",
            table: "GraduationThesisBatches",
            type: "tinyint(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "ThesisProcessRecords",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                ProjectId = table.Column<Guid>(type: "char(36)", nullable: false),
                Kind = table.Column<int>(type: "int", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                IsSuperseded = table.Column<bool>(type: "tinyint(1)", nullable: false),
                Content = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: false),
                AssignmentTitle = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                AssignmentAdvisorId = table.Column<Guid>(type: "char(36)", nullable: false),
                CreatedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                ProposedTitle = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: true),
                ProposedAdvisorId = table.Column<Guid>(type: "char(36)", nullable: true),
                ExtendProposal = table.Column<bool>(type: "tinyint(1)", nullable: false),
                RequestedDeadline = table.Column<DateTime>(type: "date", nullable: true),
                AdvisorNote = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                AdvisorReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                AdvisorReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                CollegeNote = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                CollegeReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                CollegeReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                Revision = table.Column<Guid>(type: "char(36)", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ThesisProcessRecords", x => x.Id);
                table.ForeignKey(
                    name: "FK_ThesisProcessRecords_GraduationThesisProjects_ProjectId",
                    column: x => x.ProjectId,
                    principalTable: "GraduationThesisProjects",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_ThesisProcessRecords_ProjectId_Kind_CreatedAt",
            table: "ThesisProcessRecords",
            columns: new[] { "ProjectId", "Kind", "CreatedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ThesisProcessRecords");

        migrationBuilder.DropColumn(
            name: "ManuscriptDeadlineOverride",
            table: "GraduationThesisProjects");

        migrationBuilder.DropColumn(
            name: "ProposalDeadlineOverride",
            table: "GraduationThesisProjects");

        migrationBuilder.DropColumn(
            name: "ProcessManagementEnabled",
            table: "GraduationThesisBatches");
    }
}
