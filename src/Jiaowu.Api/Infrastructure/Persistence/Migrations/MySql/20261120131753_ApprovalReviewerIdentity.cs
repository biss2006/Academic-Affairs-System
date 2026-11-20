using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261120131753_ApprovalReviewerIdentity : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "ReviewedByUserId",
            table: "GradeSubmissionBatches",
            type: "char(36)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ReviewedByUserId",
            table: "GradeSheets",
            type: "char(36)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ReviewedByUserId",
            table: "ExperimentGradeSheets",
            type: "char(36)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "AppealReviewedByUserId",
            table: "AttendanceRecords",
            type: "char(36)",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ReviewedByUserId",
            table: "GradeSubmissionBatches");

        migrationBuilder.DropColumn(
            name: "ReviewedByUserId",
            table: "GradeSheets");

        migrationBuilder.DropColumn(
            name: "ReviewedByUserId",
            table: "ExperimentGradeSheets");

        migrationBuilder.DropColumn(
            name: "AppealReviewedByUserId",
            table: "AttendanceRecords");
    }
}
