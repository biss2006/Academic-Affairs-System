using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class StatusChangeExperimentEffects : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "StudentStatusChangeExperimentEffects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentStatusChangeId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ExperimentBookingId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ExperimentSessionId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    CancelledAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StudentStatusChangeExperimentEffects", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StudentStatusChangeExperimentEffects_ExperimentBookings_Expe~",
                        column: x => x.ExperimentBookingId,
                        principalTable: "ExperimentBookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentStatusChangeExperimentEffects_ExperimentSessions_Expe~",
                        column: x => x.ExperimentSessionId,
                        principalTable: "ExperimentSessions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentStatusChangeExperimentEffects_StudentStatusChanges_St~",
                        column: x => x.StudentStatusChangeId,
                        principalTable: "StudentStatusChanges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StudentStatusChangeExperimentEffects_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_StudentStatusChangeExperimentEffects_ExperimentBookingId",
                table: "StudentStatusChangeExperimentEffects",
                column: "ExperimentBookingId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentStatusChangeExperimentEffects_ExperimentSessionId",
                table: "StudentStatusChangeExperimentEffects",
                column: "ExperimentSessionId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentStatusChangeExperimentEffects_StudentId",
                table: "StudentStatusChangeExperimentEffects",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentStatusChangeExperimentEffects_StudentStatusChangeId_E~",
                table: "StudentStatusChangeExperimentEffects",
                columns: new[] { "StudentStatusChangeId", "ExperimentBookingId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StudentStatusChangeExperimentEffects");
        }
    }
}
