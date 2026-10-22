using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class ComprehensiveAssessments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ComprehensiveAssessmentSchemes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    CollegeId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    RankingScope = table.Column<int>(type: "int", nullable: false),
                    PublicityDays = table.Column<int>(type: "int", nullable: false),
                    Notes = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    PublishedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComprehensiveAssessmentSchemes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentSchemes_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentSchemes_Colleges_CollegeId",
                        column: x => x.CollegeId,
                        principalTable: "Colleges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ComprehensiveAssessmentBatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentSchemeId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false),
                    AcademicYear = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    AcademicTermId = table.Column<Guid>(type: "char(36)", nullable: true),
                    CollegeId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CalculationStatus = table.Column<int>(type: "int", nullable: false),
                    CalculationError = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: true),
                    CalculatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    PublicityStartsAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    PublicityEndsAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    PublishedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    PublicationCount = table.Column<int>(type: "int", nullable: false),
                    Notes = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComprehensiveAssessmentBatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentBatches_AcademicTerms_AcademicTermId",
                        column: x => x.AcademicTermId,
                        principalTable: "AcademicTerms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentBatches_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentBatches_Colleges_CollegeId",
                        column: x => x.CollegeId,
                        principalTable: "Colleges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentBatches_ComprehensiveAssessmentScheme~",
                        column: x => x.ComprehensiveAssessmentSchemeId,
                        principalTable: "ComprehensiveAssessmentSchemes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ComprehensiveAssessmentDimensions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentSchemeId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Code = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    Name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    SourceType = table.Column<int>(type: "int", nullable: false),
                    Weight = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    MaxScore = table.Column<decimal>(type: "decimal(7,2)", precision: 7, scale: 2, nullable: false),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    IsRequired = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    SettingsJson = table.Column<string>(type: "text", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComprehensiveAssessmentDimensions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentDimensions_ComprehensiveAssessmentSch~",
                        column: x => x.ComprehensiveAssessmentSchemeId,
                        principalTable: "ComprehensiveAssessmentSchemes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ComprehensiveAssessmentPublications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentBatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Version = table.Column<int>(type: "int", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    PublishedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    PublishedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Note = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComprehensiveAssessmentPublications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentPublications_AspNetUsers_PublishedByU~",
                        column: x => x.PublishedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentPublications_ComprehensiveAssessmentB~",
                        column: x => x.ComprehensiveAssessmentBatchId,
                        principalTable: "ComprehensiveAssessmentBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ComprehensiveAssessmentResults",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentBatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    TotalScore = table.Column<decimal>(type: "decimal(8,2)", precision: 8, scale: 2, nullable: false),
                    ClassRank = table.Column<int>(type: "int", nullable: true),
                    MajorRank = table.Column<int>(type: "int", nullable: true),
                    CollegeRank = table.Column<int>(type: "int", nullable: true),
                    MissingRequiredDimensionCount = table.Column<int>(type: "int", nullable: false),
                    CalculatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComprehensiveAssessmentResults", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentResults_ComprehensiveAssessmentBatche~",
                        column: x => x.ComprehensiveAssessmentBatchId,
                        principalTable: "ComprehensiveAssessmentBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentResults_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ComprehensiveAssessmentRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentSchemeId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentDimensionId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Category = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    Level = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    Score = table.Column<decimal>(type: "decimal(7,2)", precision: 7, scale: 2, nullable: false),
                    CategoryCap = table.Column<decimal>(type: "decimal(7,2)", precision: 7, scale: 2, nullable: true),
                    SortOrder = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComprehensiveAssessmentRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentRules_ComprehensiveAssessmentDimensio~",
                        column: x => x.ComprehensiveAssessmentDimensionId,
                        principalTable: "ComprehensiveAssessmentDimensions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentRules_ComprehensiveAssessmentSchemes_~",
                        column: x => x.ComprehensiveAssessmentSchemeId,
                        principalTable: "ComprehensiveAssessmentSchemes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ComprehensiveAssessmentResultDetails",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentResultId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentDimensionId = table.Column<Guid>(type: "char(36)", nullable: false),
                    SourceStatus = table.Column<int>(type: "int", nullable: false),
                    RawScore = table.Column<decimal>(type: "decimal(8,2)", precision: 8, scale: 2, nullable: true),
                    WeightedScore = table.Column<decimal>(type: "decimal(8,2)", precision: 8, scale: 2, nullable: false),
                    Explanation = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    SourceSnapshotJson = table.Column<string>(type: "longtext", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComprehensiveAssessmentResultDetails", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentResultDetails_ComprehensiveAssessment~",
                        column: x => x.ComprehensiveAssessmentDimensionId,
                        principalTable: "ComprehensiveAssessmentDimensions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentResultDetails_ComprehensiveAssessmen~1",
                        column: x => x.ComprehensiveAssessmentResultId,
                        principalTable: "ComprehensiveAssessmentResults",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ComprehensiveAssessmentDeclarations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentBatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentDimensionId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentRuleId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Title = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                    Category = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    Level = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    OccurredOn = table.Column<DateTime>(type: "date", nullable: false),
                    EvidenceDescription = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    EvidenceUrl = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    ClaimedScore = table.Column<decimal>(type: "decimal(7,2)", precision: 7, scale: 2, nullable: false),
                    ApprovedScore = table.Column<decimal>(type: "decimal(7,2)", precision: 7, scale: 2, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CounselorReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    CounselorReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CounselorComment = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CollegeReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    CollegeReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CollegeComment = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComprehensiveAssessmentDeclarations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentDeclarations_ComprehensiveAssessmentB~",
                        column: x => x.ComprehensiveAssessmentBatchId,
                        principalTable: "ComprehensiveAssessmentBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentDeclarations_ComprehensiveAssessmentD~",
                        column: x => x.ComprehensiveAssessmentDimensionId,
                        principalTable: "ComprehensiveAssessmentDimensions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentDeclarations_ComprehensiveAssessmentR~",
                        column: x => x.ComprehensiveAssessmentRuleId,
                        principalTable: "ComprehensiveAssessmentRules",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentDeclarations_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ComprehensiveAssessmentAppeals",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentBatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ComprehensiveAssessmentResultDetailId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Reason = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ReviewComment = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    ReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComprehensiveAssessmentAppeals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentAppeals_ComprehensiveAssessmentBatche~",
                        column: x => x.ComprehensiveAssessmentBatchId,
                        principalTable: "ComprehensiveAssessmentBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentAppeals_ComprehensiveAssessmentResult~",
                        column: x => x.ComprehensiveAssessmentResultDetailId,
                        principalTable: "ComprehensiveAssessmentResultDetails",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ComprehensiveAssessmentAppeals_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentAppeals_ComprehensiveAssessmentBatchI~",
                table: "ComprehensiveAssessmentAppeals",
                columns: new[] { "ComprehensiveAssessmentBatchId", "StudentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentAppeals_ComprehensiveAssessmentResult~",
                table: "ComprehensiveAssessmentAppeals",
                column: "ComprehensiveAssessmentResultDetailId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentAppeals_StudentId",
                table: "ComprehensiveAssessmentAppeals",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentBatches_AcademicTermId",
                table: "ComprehensiveAssessmentBatches",
                column: "AcademicTermId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentBatches_AcademicYear_CollegeId_Status~",
                table: "ComprehensiveAssessmentBatches",
                columns: new[] { "AcademicYear", "CollegeId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentBatches_CollegeId",
                table: "ComprehensiveAssessmentBatches",
                column: "CollegeId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentBatches_ComprehensiveAssessmentScheme~",
                table: "ComprehensiveAssessmentBatches",
                column: "ComprehensiveAssessmentSchemeId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentBatches_CreatedByUserId",
                table: "ComprehensiveAssessmentBatches",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentDeclarations_ComprehensiveAssessmentB~",
                table: "ComprehensiveAssessmentDeclarations",
                columns: new[] { "ComprehensiveAssessmentBatchId", "StudentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentDeclarations_ComprehensiveAssessmentD~",
                table: "ComprehensiveAssessmentDeclarations",
                column: "ComprehensiveAssessmentDimensionId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentDeclarations_ComprehensiveAssessmentR~",
                table: "ComprehensiveAssessmentDeclarations",
                column: "ComprehensiveAssessmentRuleId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentDeclarations_StudentId_OccurredOn",
                table: "ComprehensiveAssessmentDeclarations",
                columns: new[] { "StudentId", "OccurredOn" });

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentDimensions_ComprehensiveAssessmentSch~",
                table: "ComprehensiveAssessmentDimensions",
                columns: new[] { "ComprehensiveAssessmentSchemeId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentPublications_ComprehensiveAssessmentB~",
                table: "ComprehensiveAssessmentPublications",
                columns: new[] { "ComprehensiveAssessmentBatchId", "Version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentPublications_PublishedByUserId",
                table: "ComprehensiveAssessmentPublications",
                column: "PublishedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentResultDetails_ComprehensiveAssessmen~1",
                table: "ComprehensiveAssessmentResultDetails",
                columns: new[] { "ComprehensiveAssessmentResultId", "ComprehensiveAssessmentDimensionId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentResultDetails_ComprehensiveAssessment~",
                table: "ComprehensiveAssessmentResultDetails",
                column: "ComprehensiveAssessmentDimensionId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentResults_ComprehensiveAssessmentBatch~1",
                table: "ComprehensiveAssessmentResults",
                columns: new[] { "ComprehensiveAssessmentBatchId", "StudentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentResults_ComprehensiveAssessmentBatchI~",
                table: "ComprehensiveAssessmentResults",
                columns: new[] { "ComprehensiveAssessmentBatchId", "ClassRank" });

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentResults_StudentId",
                table: "ComprehensiveAssessmentResults",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentRules_ComprehensiveAssessmentDimensio~",
                table: "ComprehensiveAssessmentRules",
                column: "ComprehensiveAssessmentDimensionId");

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentRules_ComprehensiveAssessmentSchemeId~",
                table: "ComprehensiveAssessmentRules",
                columns: new[] { "ComprehensiveAssessmentSchemeId", "ComprehensiveAssessmentDimensionId", "Category", "Level" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentSchemes_CollegeId_Status_CreatedAt",
                table: "ComprehensiveAssessmentSchemes",
                columns: new[] { "CollegeId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ComprehensiveAssessmentSchemes_CreatedByUserId",
                table: "ComprehensiveAssessmentSchemes",
                column: "CreatedByUserId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ComprehensiveAssessmentAppeals");

            migrationBuilder.DropTable(
                name: "ComprehensiveAssessmentDeclarations");

            migrationBuilder.DropTable(
                name: "ComprehensiveAssessmentPublications");

            migrationBuilder.DropTable(
                name: "ComprehensiveAssessmentResultDetails");

            migrationBuilder.DropTable(
                name: "ComprehensiveAssessmentRules");

            migrationBuilder.DropTable(
                name: "ComprehensiveAssessmentResults");

            migrationBuilder.DropTable(
                name: "ComprehensiveAssessmentDimensions");

            migrationBuilder.DropTable(
                name: "ComprehensiveAssessmentBatches");

            migrationBuilder.DropTable(
                name: "ComprehensiveAssessmentSchemes");
        }
    }
}
