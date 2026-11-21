using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261121122516_MoodleCategoryMappings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MoodleCategoryMappings",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                CollegeId = table.Column<Guid>(type: "char(36)", nullable: false),
                AcademicTermId = table.Column<Guid>(type: "char(36)", nullable: false),
                MoodleCategoryId = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MoodleCategoryMappings", x => x.Id);
                table.ForeignKey(
                    name: "FK_MoodleCategoryMappings_AcademicTerms_AcademicTermId",
                    column: x => x.AcademicTermId,
                    principalTable: "AcademicTerms",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_MoodleCategoryMappings_Colleges_CollegeId",
                    column: x => x.CollegeId,
                    principalTable: "Colleges",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_MoodleCategoryMappings_AcademicTermId",
            table: "MoodleCategoryMappings",
            column: "AcademicTermId");

        migrationBuilder.CreateIndex(
            name: "IX_MoodleCategoryMappings_CollegeId_AcademicTermId",
            table: "MoodleCategoryMappings",
            columns: new[] { "CollegeId", "AcademicTermId" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "MoodleCategoryMappings");
    }
}
