using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261211103747_ThesisTopicSelection : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "SelectionDeadline",
            table: "GraduationThesisBatches",
            type: "date",
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "SelectionEnabled",
            table: "GraduationThesisBatches",
            type: "tinyint(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.CreateTable(
            name: "ThesisTopics",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                BatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                AdvisorId = table.Column<Guid>(type: "char(36)", nullable: false),
                Title = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                Requirements = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: false),
                Capacity = table.Column<int>(type: "int", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                ReviewNote = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                Revision = table.Column<Guid>(type: "char(36)", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ThesisTopics", x => x.Id);
                table.ForeignKey(
                    name: "FK_ThesisTopics_GraduationThesisBatches_BatchId",
                    column: x => x.BatchId,
                    principalTable: "GraduationThesisBatches",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ThesisTopics_Teachers_AdvisorId",
                    column: x => x.AdvisorId,
                    principalTable: "Teachers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateTable(
            name: "ThesisSelectionApplications",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                ProjectId = table.Column<Guid>(type: "char(36)", nullable: false),
                TopicId = table.Column<Guid>(type: "char(36)", nullable: true),
                AdvisorId = table.Column<Guid>(type: "char(36)", nullable: false),
                Title = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                Statement = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                AdvisorNote = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                CollegeNote = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                Revision = table.Column<Guid>(type: "char(36)", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ThesisSelectionApplications", x => x.Id);
                table.ForeignKey(
                    name: "FK_ThesisSelectionApplications_GraduationThesisProjects_Project~",
                    column: x => x.ProjectId,
                    principalTable: "GraduationThesisProjects",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ThesisSelectionApplications_Teachers_AdvisorId",
                    column: x => x.AdvisorId,
                    principalTable: "Teachers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ThesisSelectionApplications_ThesisTopics_TopicId",
                    column: x => x.TopicId,
                    principalTable: "ThesisTopics",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_ThesisSelectionApplications_AdvisorId",
            table: "ThesisSelectionApplications",
            column: "AdvisorId");

        migrationBuilder.CreateIndex(
            name: "IX_ThesisSelectionApplications_ProjectId_Status",
            table: "ThesisSelectionApplications",
            columns: new[] { "ProjectId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_ThesisSelectionApplications_TopicId_Status",
            table: "ThesisSelectionApplications",
            columns: new[] { "TopicId", "Status" });

        migrationBuilder.CreateIndex(
            name: "IX_ThesisTopics_AdvisorId",
            table: "ThesisTopics",
            column: "AdvisorId");

        migrationBuilder.CreateIndex(
            name: "IX_ThesisTopics_BatchId_Status",
            table: "ThesisTopics",
            columns: new[] { "BatchId", "Status" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ThesisSelectionApplications");

        migrationBuilder.DropTable(
            name: "ThesisTopics");

        migrationBuilder.DropColumn(
            name: "SelectionDeadline",
            table: "GraduationThesisBatches");

        migrationBuilder.DropColumn(
            name: "SelectionEnabled",
            table: "GraduationThesisBatches");
    }
}
