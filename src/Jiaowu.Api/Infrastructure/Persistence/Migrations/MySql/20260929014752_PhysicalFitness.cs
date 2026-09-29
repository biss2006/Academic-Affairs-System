using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class PhysicalFitness : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PhysicalTestBatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false),
                    AcademicYear = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    TestDate = table.Column<DateTime>(type: "date", nullable: false),
                    StandardVersion = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    PublicationCount = table.Column<int>(type: "int", nullable: false),
                    PublishedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhysicalTestBatches", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PhysicalTestRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    PhysicalTestBatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    GradeLevel = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SpecialReason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    StandardScore = table.Column<decimal>(type: "decimal(5,1)", precision: 5, scale: 1, nullable: true),
                    BonusScore = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: true),
                    TotalScore = table.Column<decimal>(type: "decimal(5,1)", precision: 5, scale: 1, nullable: true),
                    Grade = table.Column<int>(type: "int", nullable: true),
                    CalculatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    Notes = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhysicalTestRecords", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PhysicalTestRecords_PhysicalTestBatches_PhysicalTestBatchId",
                        column: x => x.PhysicalTestBatchId,
                        principalTable: "PhysicalTestBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PhysicalTestRecords_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PhysicalTestItemResults",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    PhysicalTestRecordId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ItemCode = table.Column<int>(type: "int", nullable: false),
                    Value = table.Column<decimal>(type: "decimal(8,2)", precision: 8, scale: 2, nullable: false),
                    Unit = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Score = table.Column<decimal>(type: "decimal(5,1)", precision: 5, scale: 1, nullable: true),
                    BonusScore = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: false),
                    Weight = table.Column<decimal>(type: "decimal(4,2)", precision: 4, scale: 2, nullable: false),
                    WeightedScore = table.Column<decimal>(type: "decimal(5,1)", precision: 5, scale: 1, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PhysicalTestItemResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PhysicalTestItemResults_PhysicalTestRecords_PhysicalTestReco~",
                        column: x => x.PhysicalTestRecordId,
                        principalTable: "PhysicalTestRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_PhysicalTestBatches_AcademicYear_TestDate",
                table: "PhysicalTestBatches",
                columns: new[] { "AcademicYear", "TestDate" });

            migrationBuilder.CreateIndex(
                name: "IX_PhysicalTestItemResults_PhysicalTestRecordId_ItemCode",
                table: "PhysicalTestItemResults",
                columns: new[] { "PhysicalTestRecordId", "ItemCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PhysicalTestRecords_PhysicalTestBatchId_StudentId",
                table: "PhysicalTestRecords",
                columns: new[] { "PhysicalTestBatchId", "StudentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PhysicalTestRecords_StudentId_PhysicalTestBatchId",
                table: "PhysicalTestRecords",
                columns: new[] { "StudentId", "PhysicalTestBatchId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PhysicalTestItemResults");

            migrationBuilder.DropTable(
                name: "PhysicalTestRecords");

            migrationBuilder.DropTable(
                name: "PhysicalTestBatches");
        }
    }
}
