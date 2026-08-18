using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class TeachingEvaluationClosedLoop : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TeachingImprovementPlans",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    AcademicTermId = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeachingTaskId = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeacherId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ProblemSummary = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    Actions = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false),
                    DueDate = table.Column<DateTime>(type: "date", nullable: true),
                    Status = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeachingImprovementPlans", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TeachingImprovementPlans_AcademicTerms_AcademicTermId",
                        column: x => x.AcademicTermId,
                        principalTable: "AcademicTerms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TeachingImprovementPlans_Teachers_TeacherId",
                        column: x => x.TeacherId,
                        principalTable: "Teachers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TeachingImprovementPlans_TeachingTasks_TeachingTaskId",
                        column: x => x.TeachingTaskId,
                        principalTable: "TeachingTasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "TeachingObservationEvaluations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    AcademicTermId = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeachingTaskId = table.Column<Guid>(type: "char(36)", nullable: false),
                    EvaluatorUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Source = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Score = table.Column<int>(type: "int", nullable: false),
                    Strengths = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    Issues = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    Recommendation = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeachingObservationEvaluations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TeachingObservationEvaluations_AcademicTerms_AcademicTermId",
                        column: x => x.AcademicTermId,
                        principalTable: "AcademicTerms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TeachingObservationEvaluations_TeachingTasks_TeachingTaskId",
                        column: x => x.TeachingTaskId,
                        principalTable: "TeachingTasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "TeachingImprovementReviews",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeachingImprovementPlanId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ReviewerUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    IsApproved = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Comment = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    ReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TeachingImprovementReviews", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TeachingImprovementReviews_TeachingImprovementPlans_Teaching~",
                        column: x => x.TeachingImprovementPlanId,
                        principalTable: "TeachingImprovementPlans",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_TeachingImprovementPlans_AcademicTermId_TeacherId_Status",
                table: "TeachingImprovementPlans",
                columns: new[] { "AcademicTermId", "TeacherId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_TeachingImprovementPlans_TeacherId",
                table: "TeachingImprovementPlans",
                column: "TeacherId");

            migrationBuilder.CreateIndex(
                name: "IX_TeachingImprovementPlans_TeachingTaskId_TeacherId",
                table: "TeachingImprovementPlans",
                columns: new[] { "TeachingTaskId", "TeacherId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TeachingImprovementReviews_TeachingImprovementPlanId_Reviewe~",
                table: "TeachingImprovementReviews",
                columns: new[] { "TeachingImprovementPlanId", "ReviewedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TeachingObservationEvaluations_AcademicTermId_TeachingTaskId~",
                table: "TeachingObservationEvaluations",
                columns: new[] { "AcademicTermId", "TeachingTaskId", "Source" });

            migrationBuilder.CreateIndex(
                name: "IX_TeachingObservationEvaluations_TeachingTaskId_EvaluatorUserI~",
                table: "TeachingObservationEvaluations",
                columns: new[] { "TeachingTaskId", "EvaluatorUserId", "Source" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TeachingImprovementReviews");

            migrationBuilder.DropTable(
                name: "TeachingObservationEvaluations");

            migrationBuilder.DropTable(
                name: "TeachingImprovementPlans");
        }
    }
}
