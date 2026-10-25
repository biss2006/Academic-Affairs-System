using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class ComprehensiveAssessmentLiveLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LiveCalculatedAt",
                table: "ComprehensiveAssessmentBatches",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LiveCalculationError",
                table: "ComprehensiveAssessmentBatches",
                type: "varchar(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LiveCalculationStatus",
                table: "ComprehensiveAssessmentBatches",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<bool>(
                name: "LiveEstimationEnabled",
                table: "ComprehensiveAssessmentBatches",
                type: "tinyint(1)",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "PendingCalculationMode",
                table: "ComprehensiveAssessmentBatches",
                type: "int",
                nullable: false,
                defaultValue: 2);

            migrationBuilder.AddColumn<DateTime>(
                name: "PlanPublishedAt",
                table: "ComprehensiveAssessmentBatches",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ComprehensiveAssessmentDimensionLocks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentBatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentDimensionId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    PlannedLockAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    DataCutoffAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    LockedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    LockedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Version = table.Column<int>(type: "int", nullable: false),
                    StudentCount = table.Column<int>(type: "int", nullable: false),
                    MissingCount = table.Column<int>(type: "int", nullable: false),
                    ExemptCount = table.Column<int>(type: "int", nullable: false),
                    LastError = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: true),
                    UnlockReason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComprehensiveAssessmentDimensionLocks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentDimensionLocks_ComprehensiveAssessmen~",
                        column: x => x.ComprehensiveAssessmentBatchId,
                        principalTable: "ComprehensiveAssessmentBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentDimensionLocks_ComprehensiveAssessme~1",
                        column: x => x.ComprehensiveAssessmentDimensionId,
                        principalTable: "ComprehensiveAssessmentDimensions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ComprehensiveAssessmentLiveResults",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentBatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    EstimatedTotalScore = table.Column<decimal>(type: "decimal(8,2)", precision: 8, scale: 2, nullable: false),
                    MissingRequiredDimensionCount = table.Column<int>(type: "int", nullable: false),
                    CalculatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComprehensiveAssessmentLiveResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentLiveResults_ComprehensiveAssessmentBa~",
                        column: x => x.ComprehensiveAssessmentBatchId,
                        principalTable: "ComprehensiveAssessmentBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentLiveResults_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ComprehensiveAssessmentScheduleNodes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentBatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    NodeType = table.Column<int>(type: "int", nullable: false),
                    ScheduledAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ExecutionMode = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CompletedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CompletedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Note = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComprehensiveAssessmentScheduleNodes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentScheduleNodes_ComprehensiveAssessment~",
                        column: x => x.ComprehensiveAssessmentBatchId,
                        principalTable: "ComprehensiveAssessmentBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ComprehensiveAssessmentDimensionSnapshots",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentDimensionLockId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    SourceStatus = table.Column<int>(type: "int", nullable: false),
                    RawScore = table.Column<decimal>(type: "decimal(7,2)", precision: 7, scale: 2, nullable: true),
                    Explanation = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    SourceSnapshotJson = table.Column<string>(type: "longtext", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComprehensiveAssessmentDimensionSnapshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentDimensionSnapshots_ComprehensiveAsses~",
                        column: x => x.ComprehensiveAssessmentDimensionLockId,
                        principalTable: "ComprehensiveAssessmentDimensionLocks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentDimensionSnapshots_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ComprehensiveAssessmentLiveResultDetails",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentLiveResultId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentDimensionId = table.Column<Guid>(type: "char(36)", nullable: false),
                    SourceStatus = table.Column<int>(type: "int", nullable: false),
                    RawScore = table.Column<decimal>(type: "decimal(7,2)", precision: 7, scale: 2, nullable: true),
                    WeightedScore = table.Column<decimal>(type: "decimal(8,2)", precision: 8, scale: 2, nullable: false),
                    IsLocked = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    LockVersion = table.Column<int>(type: "int", nullable: true),
                    Explanation = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    SourceSnapshotJson = table.Column<string>(type: "longtext", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComprehensiveAssessmentLiveResultDetails", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentLiveResultDetails_ComprehensiveAssess~",
                        column: x => x.ComprehensiveAssessmentDimensionId,
                        principalTable: "ComprehensiveAssessmentDimensions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentLiveResultDetails_ComprehensiveAsses~1",
                        column: x => x.ComprehensiveAssessmentLiveResultId,
                        principalTable: "ComprehensiveAssessmentLiveResults",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentBatches_LiveEstimationEnabled_Status_~",
                table: "ComprehensiveAssessmentBatches",
                columns: new[] { "LiveEstimationEnabled", "Status", "LiveCalculationStatus", "LiveCalculatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentDimensionLocks_ComprehensiveAssessme~1",
                table: "ComprehensiveAssessmentDimensionLocks",
                columns: new[] { "ComprehensiveAssessmentBatchId", "ComprehensiveAssessmentDimensionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentDimensionLocks_ComprehensiveAssessmen~",
                table: "ComprehensiveAssessmentDimensionLocks",
                column: "ComprehensiveAssessmentDimensionId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentDimensionLocks_Status_PlannedLockAt",
                table: "ComprehensiveAssessmentDimensionLocks",
                columns: new[] { "Status", "PlannedLockAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentDimensionSnapshots_ComprehensiveAsses~",
                table: "ComprehensiveAssessmentDimensionSnapshots",
                columns: new[] { "ComprehensiveAssessmentDimensionLockId", "StudentId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentDimensionSnapshots_StudentId",
                table: "ComprehensiveAssessmentDimensionSnapshots",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentLiveResultDetails_ComprehensiveAsses~1",
                table: "ComprehensiveAssessmentLiveResultDetails",
                columns: new[] { "ComprehensiveAssessmentLiveResultId", "ComprehensiveAssessmentDimensionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentLiveResultDetails_ComprehensiveAssess~",
                table: "ComprehensiveAssessmentLiveResultDetails",
                column: "ComprehensiveAssessmentDimensionId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentLiveResults_ComprehensiveAssessmentBa~",
                table: "ComprehensiveAssessmentLiveResults",
                columns: new[] { "ComprehensiveAssessmentBatchId", "StudentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentLiveResults_StudentId",
                table: "ComprehensiveAssessmentLiveResults",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentScheduleNodes_ComprehensiveAssessment~",
                table: "ComprehensiveAssessmentScheduleNodes",
                columns: new[] { "ComprehensiveAssessmentBatchId", "NodeType" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentScheduleNodes_Status_ScheduledAt",
                table: "ComprehensiveAssessmentScheduleNodes",
                columns: new[] { "Status", "ScheduledAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ComprehensiveAssessmentDimensionSnapshots");

            migrationBuilder.DropTable(
                name: "ComprehensiveAssessmentLiveResultDetails");

            migrationBuilder.DropTable(
                name: "ComprehensiveAssessmentScheduleNodes");

            migrationBuilder.DropTable(
                name: "ComprehensiveAssessmentDimensionLocks");

            migrationBuilder.DropTable(
                name: "ComprehensiveAssessmentLiveResults");

            migrationBuilder.DropIndex(
                name: "IX_ComprehensiveAssessmentBatches_LiveEstimationEnabled_Status_~",
                table: "ComprehensiveAssessmentBatches");

            migrationBuilder.DropColumn(
                name: "LiveCalculatedAt",
                table: "ComprehensiveAssessmentBatches");

            migrationBuilder.DropColumn(
                name: "LiveCalculationError",
                table: "ComprehensiveAssessmentBatches");

            migrationBuilder.DropColumn(
                name: "LiveCalculationStatus",
                table: "ComprehensiveAssessmentBatches");

            migrationBuilder.DropColumn(
                name: "LiveEstimationEnabled",
                table: "ComprehensiveAssessmentBatches");

            migrationBuilder.DropColumn(
                name: "PendingCalculationMode",
                table: "ComprehensiveAssessmentBatches");

            migrationBuilder.DropColumn(
                name: "PlanPublishedAt",
                table: "ComprehensiveAssessmentBatches");
        }
    }
}
