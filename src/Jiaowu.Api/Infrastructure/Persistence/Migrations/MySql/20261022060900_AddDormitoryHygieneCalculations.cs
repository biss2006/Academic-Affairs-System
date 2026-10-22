using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class AddDormitoryHygieneCalculations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DormitoryHygieneCalculations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    AcademicTermId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    SelectedBatchCount = table.Column<int>(type: "int", nullable: false),
                    StudentCount = table.Column<int>(type: "int", nullable: false),
                    StudentWithoutScoreCount = table.Column<int>(type: "int", nullable: false),
                    StartedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ErrorMessage = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DormitoryHygieneCalculations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DormitoryHygieneCalculations_AcademicTerms_AcademicTermId",
                        column: x => x.AcademicTermId,
                        principalTable: "AcademicTerms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DormitoryHygieneCalculations_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DormitoryHygieneCalculationBatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    DormitoryHygieneCalculationId = table.Column<Guid>(type: "char(36)", nullable: false),
                    DormitoryHygieneBatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DormitoryHygieneCalculationBatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DormitoryHygieneCalculationBatches_DormitoryHygieneBatches_D~",
                        column: x => x.DormitoryHygieneBatchId,
                        principalTable: "DormitoryHygieneBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DormitoryHygieneCalculationBatches_DormitoryHygieneCalculati~",
                        column: x => x.DormitoryHygieneCalculationId,
                        principalTable: "DormitoryHygieneCalculations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DormitoryHygieneStudentSummaries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    DormitoryHygieneCalculationId = table.Column<Guid>(type: "char(36)", nullable: false),
                    AcademicTermId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    AverageScore = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: true),
                    ExpectedBatchCount = table.Column<int>(type: "int", nullable: false),
                    IncludedScoreCount = table.Column<int>(type: "int", nullable: false),
                    MissingScoreCount = table.Column<int>(type: "int", nullable: false),
                    ViolationCount = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DormitoryHygieneStudentSummaries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DormitoryHygieneStudentSummaries_AcademicTerms_AcademicTermId",
                        column: x => x.AcademicTermId,
                        principalTable: "AcademicTerms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DormitoryHygieneStudentSummaries_DormitoryHygieneCalculation~",
                        column: x => x.DormitoryHygieneCalculationId,
                        principalTable: "DormitoryHygieneCalculations",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DormitoryHygieneStudentSummaries_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryHygieneCalculationBatches_DormitoryHygieneBatchId",
                table: "DormitoryHygieneCalculationBatches",
                column: "DormitoryHygieneBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryHygieneCalculationBatches_DormitoryHygieneCalculati~",
                table: "DormitoryHygieneCalculationBatches",
                columns: new[] { "DormitoryHygieneCalculationId", "DormitoryHygieneBatchId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryHygieneCalculations_AcademicTermId_Status_CreatedAt",
                table: "DormitoryHygieneCalculations",
                columns: new[] { "AcademicTermId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryHygieneCalculations_CreatedByUserId",
                table: "DormitoryHygieneCalculations",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryHygieneStudentSummaries_AcademicTermId_StudentId",
                table: "DormitoryHygieneStudentSummaries",
                columns: new[] { "AcademicTermId", "StudentId" });

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryHygieneStudentSummaries_DormitoryHygieneCalculation~",
                table: "DormitoryHygieneStudentSummaries",
                columns: new[] { "DormitoryHygieneCalculationId", "StudentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryHygieneStudentSummaries_StudentId",
                table: "DormitoryHygieneStudentSummaries",
                column: "StudentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DormitoryHygieneCalculationBatches");

            migrationBuilder.DropTable(
                name: "DormitoryHygieneStudentSummaries");

            migrationBuilder.DropTable(
                name: "DormitoryHygieneCalculations");
        }
    }
}
