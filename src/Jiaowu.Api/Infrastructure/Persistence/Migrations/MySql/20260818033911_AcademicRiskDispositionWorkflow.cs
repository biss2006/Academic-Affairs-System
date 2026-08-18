using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class AcademicRiskDispositionWorkflow : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AcademicRiskCases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    WarningRecordId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    AssignedCounselorUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    FollowUpDueDate = table.Column<DateTime>(type: "date", nullable: false),
                    ReviewDate = table.Column<DateTime>(type: "date", nullable: true),
                    TaskCompletedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademicRiskCases", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AcademicRiskCases_AspNetUsers_AssignedCounselorUserId",
                        column: x => x.AssignedCounselorUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AcademicRiskCases_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AcademicRiskCases_WarningRecords_WarningRecordId",
                        column: x => x.WarningRecordId,
                        principalTable: "WarningRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "AcademicRiskCaseEntries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    AcademicRiskCaseId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    Content = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    RecordedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AcademicRiskCaseEntries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AcademicRiskCaseEntries_AcademicRiskCases_AcademicRiskCaseId",
                        column: x => x.AcademicRiskCaseId,
                        principalTable: "AcademicRiskCases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_AcademicRiskCaseEntries_AspNetUsers_RecordedByUserId",
                        column: x => x.RecordedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_AcademicRiskCaseEntries_AcademicRiskCaseId_OccurredAt",
                table: "AcademicRiskCaseEntries",
                columns: new[] { "AcademicRiskCaseId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademicRiskCaseEntries_RecordedByUserId",
                table: "AcademicRiskCaseEntries",
                column: "RecordedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_AcademicRiskCases_AssignedCounselorUserId_Status_FollowUpDue~",
                table: "AcademicRiskCases",
                columns: new[] { "AssignedCounselorUserId", "Status", "FollowUpDueDate" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademicRiskCases_StudentId_Status",
                table: "AcademicRiskCases",
                columns: new[] { "StudentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AcademicRiskCases_WarningRecordId",
                table: "AcademicRiskCases",
                column: "WarningRecordId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AcademicRiskCaseEntries");

            migrationBuilder.DropTable(
                name: "AcademicRiskCases");
        }
    }
}
