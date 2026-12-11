using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261211112139_ThesisQualityAndFinalConfirmation : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "AdvisorScore",
            table: "ThesisManuscripts",
            type: "decimal(5,2)",
            precision: 5,
            scale: 2,
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "ReviewerScore",
            table: "ThesisManuscripts",
            type: "decimal(5,2)",
            precision: 5,
            scale: 2,
            nullable: true);

        migrationBuilder.AddColumn<bool>(
            name: "AdvisorApproved",
            table: "ThesisFinalSubmissions",
            type: "tinyint(1)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "AdvisorNote",
            table: "ThesisFinalSubmissions",
            type: "varchar(1000)",
            maxLength: 1000,
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "AdvisorReviewedAt",
            table: "ThesisFinalSubmissions",
            type: "datetime(6)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "AdvisorReviewedByUserId",
            table: "ThesisFinalSubmissions",
            type: "char(36)",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "AdvisorScore",
            table: "ThesisDefenseRounds",
            type: "decimal(5,2)",
            precision: 5,
            scale: 2,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "AdvisorWeight",
            table: "ThesisDefenseRounds",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<decimal>(
            name: "DefenseScore",
            table: "ThesisDefenseRounds",
            type: "decimal(5,2)",
            precision: 5,
            scale: 2,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "DefenseWeight",
            table: "ThesisDefenseRounds",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<decimal>(
            name: "ReviewerScore",
            table: "ThesisDefenseRounds",
            type: "decimal(5,2)",
            precision: 5,
            scale: 2,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "ReviewerWeight",
            table: "ThesisDefenseRounds",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "EligibilityNote",
            table: "GraduationThesisProjects",
            type: "varchar(1000)",
            maxLength: 1000,
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "EligibilityReviewedAt",
            table: "GraduationThesisProjects",
            type: "datetime(6)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "EligibilityReviewedByUserId",
            table: "GraduationThesisProjects",
            type: "char(36)",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "EligibleManuscriptId",
            table: "GraduationThesisProjects",
            type: "char(36)",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "AdvisorWeight",
            table: "GraduationThesisBatches",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "DefenseWeight",
            table: "GraduationThesisBatches",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<bool>(
            name: "QualityManagementEnabled",
            table: "GraduationThesisBatches",
            type: "tinyint(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<int>(
            name: "ReviewerWeight",
            table: "GraduationThesisBatches",
            type: "int",
            nullable: false,
            defaultValue: 0);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "AdvisorScore",
            table: "ThesisManuscripts");

        migrationBuilder.DropColumn(
            name: "ReviewerScore",
            table: "ThesisManuscripts");

        migrationBuilder.DropColumn(
            name: "AdvisorApproved",
            table: "ThesisFinalSubmissions");

        migrationBuilder.DropColumn(
            name: "AdvisorNote",
            table: "ThesisFinalSubmissions");

        migrationBuilder.DropColumn(
            name: "AdvisorReviewedAt",
            table: "ThesisFinalSubmissions");

        migrationBuilder.DropColumn(
            name: "AdvisorReviewedByUserId",
            table: "ThesisFinalSubmissions");

        migrationBuilder.DropColumn(
            name: "AdvisorScore",
            table: "ThesisDefenseRounds");

        migrationBuilder.DropColumn(
            name: "AdvisorWeight",
            table: "ThesisDefenseRounds");

        migrationBuilder.DropColumn(
            name: "DefenseScore",
            table: "ThesisDefenseRounds");

        migrationBuilder.DropColumn(
            name: "DefenseWeight",
            table: "ThesisDefenseRounds");

        migrationBuilder.DropColumn(
            name: "ReviewerScore",
            table: "ThesisDefenseRounds");

        migrationBuilder.DropColumn(
            name: "ReviewerWeight",
            table: "ThesisDefenseRounds");

        migrationBuilder.DropColumn(
            name: "EligibilityNote",
            table: "GraduationThesisProjects");

        migrationBuilder.DropColumn(
            name: "EligibilityReviewedAt",
            table: "GraduationThesisProjects");

        migrationBuilder.DropColumn(
            name: "EligibilityReviewedByUserId",
            table: "GraduationThesisProjects");

        migrationBuilder.DropColumn(
            name: "EligibleManuscriptId",
            table: "GraduationThesisProjects");

        migrationBuilder.DropColumn(
            name: "AdvisorWeight",
            table: "GraduationThesisBatches");

        migrationBuilder.DropColumn(
            name: "DefenseWeight",
            table: "GraduationThesisBatches");

        migrationBuilder.DropColumn(
            name: "QualityManagementEnabled",
            table: "GraduationThesisBatches");

        migrationBuilder.DropColumn(
            name: "ReviewerWeight",
            table: "GraduationThesisBatches");
    }
}
