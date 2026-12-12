using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261212120457_DegreeAwardThesisSnapshots : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "ThesisProjectId",
            table: "DegreeAwardResults",
            type: "char(36)",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "ThesisPublishedAt",
            table: "DegreeAwardResults",
            type: "datetime(6)",
            nullable: true);

        migrationBuilder.AddColumn<decimal>(
            name: "ThesisScore",
            table: "DegreeAwardResults",
            type: "decimal(5,2)",
            precision: 5,
            scale: 2,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "ThesisStatus",
            table: "DegreeAwardResults",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<string>(
            name: "ThesisTitle",
            table: "DegreeAwardResults",
            type: "varchar(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "ThesisRequirement",
            table: "DegreeAwardBatches",
            type: "int",
            nullable: false,
            defaultValue: 0);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ThesisProjectId",
            table: "DegreeAwardResults");

        migrationBuilder.DropColumn(
            name: "ThesisPublishedAt",
            table: "DegreeAwardResults");

        migrationBuilder.DropColumn(
            name: "ThesisScore",
            table: "DegreeAwardResults");

        migrationBuilder.DropColumn(
            name: "ThesisStatus",
            table: "DegreeAwardResults");

        migrationBuilder.DropColumn(
            name: "ThesisTitle",
            table: "DegreeAwardResults");

        migrationBuilder.DropColumn(
            name: "ThesisRequirement",
            table: "DegreeAwardBatches");
    }
}
