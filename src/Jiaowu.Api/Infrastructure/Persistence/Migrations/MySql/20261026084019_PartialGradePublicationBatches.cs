using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class PartialGradePublicationBatches : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "GradeSubmissionBatchId",
                table: "GradeScoreSubmissions",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "PublishedAt",
                table: "GradeRecords",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE `GradeRecords` AS `record`
                INNER JOIN `GradeSheets` AS `sheet`
                    ON `record`.`GradeSheetId` = `sheet`.`Id`
                SET `record`.`PublishedAt` = COALESCE(`sheet`.`PublishedAt`, `sheet`.`UpdatedAt`)
                WHERE `sheet`.`Status` = 4;
                """);

            migrationBuilder.CreateTable(
                name: "GradeSubmissionBatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    GradeSheetId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SubmittedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ReviewComment = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    SubmittedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    ReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GradeSubmissionBatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GradeSubmissionBatches_GradeSheets_GradeSheetId",
                        column: x => x.GradeSheetId,
                        principalTable: "GradeSheets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "GradeSubmissionBatchRecords",
                columns: table => new
                {
                    GradeSubmissionBatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    GradeRecordId = table.Column<Guid>(type: "char(36)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GradeSubmissionBatchRecords", x => new { x.GradeSubmissionBatchId, x.GradeRecordId });
                    table.ForeignKey(
                        name: "FK_GradeSubmissionBatchRecords_GradeRecords_GradeRecordId",
                        column: x => x.GradeRecordId,
                        principalTable: "GradeRecords",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_GradeSubmissionBatchRecords_GradeSubmissionBatches_GradeSubm~",
                        column: x => x.GradeSubmissionBatchId,
                        principalTable: "GradeSubmissionBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_GradeScoreSubmissions_GradeSubmissionBatchId",
                table: "GradeScoreSubmissions",
                column: "GradeSubmissionBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_GradeRecords_PublishedAt",
                table: "GradeRecords",
                column: "PublishedAt");

            migrationBuilder.CreateIndex(
                name: "IX_GradeSubmissionBatches_GradeSheetId_Status",
                table: "GradeSubmissionBatches",
                columns: new[] { "GradeSheetId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_GradeSubmissionBatches_SubmittedByUserId",
                table: "GradeSubmissionBatches",
                column: "SubmittedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_GradeSubmissionBatchRecords_GradeRecordId",
                table: "GradeSubmissionBatchRecords",
                column: "GradeRecordId");

            migrationBuilder.AddForeignKey(
                name: "FK_GradeScoreSubmissions_GradeSubmissionBatches_GradeSubmission~",
                table: "GradeScoreSubmissions",
                column: "GradeSubmissionBatchId",
                principalTable: "GradeSubmissionBatches",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_GradeScoreSubmissions_GradeSubmissionBatches_GradeSubmission~",
                table: "GradeScoreSubmissions");

            migrationBuilder.DropTable(
                name: "GradeSubmissionBatchRecords");

            migrationBuilder.DropTable(
                name: "GradeSubmissionBatches");

            migrationBuilder.DropIndex(
                name: "IX_GradeScoreSubmissions_GradeSubmissionBatchId",
                table: "GradeScoreSubmissions");

            migrationBuilder.DropIndex(
                name: "IX_GradeRecords_PublishedAt",
                table: "GradeRecords");

            migrationBuilder.DropColumn(
                name: "GradeSubmissionBatchId",
                table: "GradeScoreSubmissions");

            migrationBuilder.DropColumn(
                name: "PublishedAt",
                table: "GradeRecords");
        }
    }
}
