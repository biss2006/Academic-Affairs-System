using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class StatusChangeGradeArchive : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StudentStatusChangeGradeArchives",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentStatusChangeId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    TeachingTaskId = table.Column<Guid>(type: "char(36)", nullable: false),
                    GradeSheetId = table.Column<Guid>(type: "char(36)", nullable: false),
                    OriginalGradeRecordId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ArchivedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ArchivedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    SnapshotJson = table.Column<string>(type: "longtext", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentStatusChangeGradeArchives", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudentStatusChangeGradeArchives_GradeSheets_GradeSheetId",
                        column: x => x.GradeSheetId,
                        principalTable: "GradeSheets",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentStatusChangeGradeArchives_StudentStatusChanges_Studen~",
                        column: x => x.StudentStatusChangeId,
                        principalTable: "StudentStatusChanges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentStatusChangeGradeArchives_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentStatusChangeGradeArchives_TeachingTasks_TeachingTaskId",
                        column: x => x.TeachingTaskId,
                        principalTable: "TeachingTasks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_StudentStatusChangeGradeArchives_GradeSheetId",
                table: "StudentStatusChangeGradeArchives",
                column: "GradeSheetId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentStatusChangeGradeArchives_StudentId_TeachingTaskId",
                table: "StudentStatusChangeGradeArchives",
                columns: new[] { "StudentId", "TeachingTaskId" });

            migrationBuilder.CreateIndex(
                name: "IX_StudentStatusChangeGradeArchives_StudentStatusChangeId_Origi~",
                table: "StudentStatusChangeGradeArchives",
                columns: new[] { "StudentStatusChangeId", "OriginalGradeRecordId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StudentStatusChangeGradeArchives_TeachingTaskId",
                table: "StudentStatusChangeGradeArchives",
                column: "TeachingTaskId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StudentStatusChangeGradeArchives");
        }
    }
}
