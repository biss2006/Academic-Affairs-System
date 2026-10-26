using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class PartialGradeSubmissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GradeScoreSubmissions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    GradeRecordId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComponentType = table.Column<int>(type: "int", nullable: false),
                    GradeItemId = table.Column<Guid>(type: "char(36)", nullable: false),
                    SubmittedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GradeScoreSubmissions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GradeScoreSubmissions_GradeRecords_GradeRecordId",
                        column: x => x.GradeRecordId,
                        principalTable: "GradeRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_GradeScoreSubmissions_GradeRecordId_ComponentType_GradeItemId",
                table: "GradeScoreSubmissions",
                columns: new[] { "GradeRecordId", "ComponentType", "GradeItemId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GradeScoreSubmissions_SubmittedByUserId",
                table: "GradeScoreSubmissions",
                column: "SubmittedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GradeScoreSubmissions");
        }
    }
}
