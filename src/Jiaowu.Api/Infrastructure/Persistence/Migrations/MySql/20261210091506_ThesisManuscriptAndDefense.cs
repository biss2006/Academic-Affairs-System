using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261210091506_ThesisManuscriptAndDefense : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "Progress",
            table: "GraduationThesisProjects",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTime>(
            name: "ResultPublishedAt",
            table: "GraduationThesisProjects",
            type: "datetime(6)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ResultPublishedByUserId",
            table: "GraduationThesisProjects",
            type: "char(36)",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "ManuscriptDeadline",
            table: "GraduationThesisBatches",
            type: "date",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "ThesisDefensePanels",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                BatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                Name = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false),
                StartsAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                Location = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                ChairId = table.Column<Guid>(type: "char(36)", nullable: false),
                Revision = table.Column<Guid>(type: "char(36)", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ThesisDefensePanels", x => x.Id);
                table.ForeignKey(
                    name: "FK_ThesisDefensePanels_GraduationThesisBatches_BatchId",
                    column: x => x.BatchId,
                    principalTable: "GraduationThesisBatches",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ThesisDefensePanels_Teachers_ChairId",
                    column: x => x.ChairId,
                    principalTable: "Teachers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateTable(
            name: "ThesisManuscripts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                ProjectId = table.Column<Guid>(type: "char(36)", nullable: false),
                Version = table.Column<int>(type: "int", nullable: false),
                IsDefenseRevision = table.Column<bool>(type: "tinyint(1)", nullable: false),
                StudentNote = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                AdvisorReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                AdvisorReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                AdvisorApproved = table.Column<bool>(type: "tinyint(1)", nullable: true),
                AdvisorNote = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                ReviewerId = table.Column<Guid>(type: "char(36)", nullable: true),
                ReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                ReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                AdmittedToDefense = table.Column<bool>(type: "tinyint(1)", nullable: true),
                ReviewerNote = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ThesisManuscripts", x => x.Id);
                table.ForeignKey(
                    name: "FK_ThesisManuscripts_GraduationThesisProjects_ProjectId",
                    column: x => x.ProjectId,
                    principalTable: "GraduationThesisProjects",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ThesisManuscripts_Teachers_ReviewerId",
                    column: x => x.ReviewerId,
                    principalTable: "Teachers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateTable(
            name: "ThesisDefensePanelMembers",
            columns: table => new
            {
                PanelId = table.Column<Guid>(type: "char(36)", nullable: false),
                TeacherId = table.Column<Guid>(type: "char(36)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ThesisDefensePanelMembers", x => new { x.PanelId, x.TeacherId });
                table.ForeignKey(
                    name: "FK_ThesisDefensePanelMembers_Teachers_TeacherId",
                    column: x => x.TeacherId,
                    principalTable: "Teachers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ThesisDefensePanelMembers_ThesisDefensePanels_PanelId",
                    column: x => x.PanelId,
                    principalTable: "ThesisDefensePanels",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateTable(
            name: "ThesisDefenseRounds",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                ProjectId = table.Column<Guid>(type: "char(36)", nullable: false),
                PanelId = table.Column<Guid>(type: "char(36)", nullable: false),
                ManuscriptId = table.Column<Guid>(type: "char(36)", nullable: false),
                Round = table.Column<int>(type: "int", nullable: false),
                Decision = table.Column<int>(type: "int", nullable: true),
                Score = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                Note = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                DecidedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                DecidedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ThesisDefenseRounds", x => x.Id);
                table.ForeignKey(
                    name: "FK_ThesisDefenseRounds_GraduationThesisProjects_ProjectId",
                    column: x => x.ProjectId,
                    principalTable: "GraduationThesisProjects",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ThesisDefenseRounds_ThesisDefensePanels_PanelId",
                    column: x => x.PanelId,
                    principalTable: "ThesisDefensePanels",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ThesisDefenseRounds_ThesisManuscripts_ManuscriptId",
                    column: x => x.ManuscriptId,
                    principalTable: "ThesisManuscripts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_ThesisDefensePanelMembers_TeacherId",
            table: "ThesisDefensePanelMembers",
            column: "TeacherId");

        migrationBuilder.CreateIndex(
            name: "IX_ThesisDefensePanels_BatchId_Name",
            table: "ThesisDefensePanels",
            columns: new[] { "BatchId", "Name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ThesisDefensePanels_ChairId",
            table: "ThesisDefensePanels",
            column: "ChairId");

        migrationBuilder.CreateIndex(
            name: "IX_ThesisDefenseRounds_ManuscriptId",
            table: "ThesisDefenseRounds",
            column: "ManuscriptId");

        migrationBuilder.CreateIndex(
            name: "IX_ThesisDefenseRounds_PanelId",
            table: "ThesisDefenseRounds",
            column: "PanelId");

        migrationBuilder.CreateIndex(
            name: "IX_ThesisDefenseRounds_ProjectId_Round",
            table: "ThesisDefenseRounds",
            columns: new[] { "ProjectId", "Round" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ThesisManuscripts_ProjectId_Version",
            table: "ThesisManuscripts",
            columns: new[] { "ProjectId", "Version" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ThesisManuscripts_ReviewerId",
            table: "ThesisManuscripts",
            column: "ReviewerId");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ThesisDefensePanelMembers");

        migrationBuilder.DropTable(
            name: "ThesisDefenseRounds");

        migrationBuilder.DropTable(
            name: "ThesisDefensePanels");

        migrationBuilder.DropTable(
            name: "ThesisManuscripts");

        migrationBuilder.DropColumn(
            name: "Progress",
            table: "GraduationThesisProjects");

        migrationBuilder.DropColumn(
            name: "ResultPublishedAt",
            table: "GraduationThesisProjects");

        migrationBuilder.DropColumn(
            name: "ResultPublishedByUserId",
            table: "GraduationThesisProjects");

        migrationBuilder.DropColumn(
            name: "ManuscriptDeadline",
            table: "GraduationThesisBatches");
    }
}
