using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class CourseEquivalencyRulesAndWaitlistAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CourseEquivalencyRuleId",
                table: "CourseSubstitutions",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "WaitlistResolutionReason",
                table: "CourseEnrollments",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "WaitlistResolvedAt",
                table: "CourseEnrollments",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CourseEquivalencyRules",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    OriginalCourseId = table.Column<Guid>(type: "char(36)", nullable: false),
                    SubstituteCourseId = table.Column<Guid>(type: "char(36)", nullable: false),
                    MajorId = table.Column<Guid>(type: "char(36)", nullable: true),
                    EffectiveGrade = table.Column<int>(type: "int", nullable: true),
                    IsEnabled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Notes = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CourseEquivalencyRules", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CourseEquivalencyRules_Courses_OriginalCourseId",
                        column: x => x.OriginalCourseId,
                        principalTable: "Courses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CourseEquivalencyRules_Courses_SubstituteCourseId",
                        column: x => x.SubstituteCourseId,
                        principalTable: "Courses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CourseEquivalencyRules_Majors_MajorId",
                        column: x => x.MajorId,
                        principalTable: "Majors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_CourseSubstitutions_CourseEquivalencyRuleId",
                table: "CourseSubstitutions",
                column: "CourseEquivalencyRuleId");

            migrationBuilder.CreateIndex(
                name: "IX_CourseEquivalencyRules_IsEnabled_OriginalCourseId",
                table: "CourseEquivalencyRules",
                columns: new[] { "IsEnabled", "OriginalCourseId" });

            migrationBuilder.CreateIndex(
                name: "IX_CourseEquivalencyRules_MajorId",
                table: "CourseEquivalencyRules",
                column: "MajorId");

            migrationBuilder.CreateIndex(
                name: "IX_CourseEquivalencyRules_OriginalCourseId_SubstituteCourseId_M~",
                table: "CourseEquivalencyRules",
                columns: new[] { "OriginalCourseId", "SubstituteCourseId", "MajorId", "EffectiveGrade" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CourseEquivalencyRules_SubstituteCourseId",
                table: "CourseEquivalencyRules",
                column: "SubstituteCourseId");

            migrationBuilder.AddForeignKey(
                name: "FK_CourseSubstitutions_CourseEquivalencyRules_CourseEquivalency~",
                table: "CourseSubstitutions",
                column: "CourseEquivalencyRuleId",
                principalTable: "CourseEquivalencyRules",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_CourseSubstitutions_CourseEquivalencyRules_CourseEquivalency~",
                table: "CourseSubstitutions");

            migrationBuilder.DropTable(
                name: "CourseEquivalencyRules");

            migrationBuilder.DropIndex(
                name: "IX_CourseSubstitutions_CourseEquivalencyRuleId",
                table: "CourseSubstitutions");

            migrationBuilder.DropColumn(
                name: "CourseEquivalencyRuleId",
                table: "CourseSubstitutions");

            migrationBuilder.DropColumn(
                name: "WaitlistResolutionReason",
                table: "CourseEnrollments");

            migrationBuilder.DropColumn(
                name: "WaitlistResolvedAt",
                table: "CourseEnrollments");
        }
    }
}
