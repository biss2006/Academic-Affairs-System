using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class MilitaryDischargeReports : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StudentMilitaryDischargeReports",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    EnlistmentChangeId = table.Column<Guid>(type: "char(36)", nullable: false),
                    DischargeDate = table.Column<DateTime>(type: "date", nullable: false),
                    ReportedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ReportedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Notes = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentMilitaryDischargeReports", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudentMilitaryDischargeReports_StudentStatusChanges_Enlistm~",
                        column: x => x.EnlistmentChangeId,
                        principalTable: "StudentStatusChanges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentMilitaryDischargeReports_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_StudentMilitaryDischargeReports_EnlistmentChangeId",
                table: "StudentMilitaryDischargeReports",
                column: "EnlistmentChangeId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentMilitaryDischargeReports_StudentId_ReportedAt",
                table: "StudentMilitaryDischargeReports",
                columns: new[] { "StudentId", "ReportedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StudentMilitaryDischargeReports");
        }
    }
}
