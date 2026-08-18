using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class ClassroomRepairClosedLoop : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AvailabilityStatus",
                table: "Classrooms",
                type: "int",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.CreateTable(
                name: "ClassroomEquipment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ClassroomId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Name = table.Column<string>(type: "varchar(80)", maxLength: 80, nullable: false),
                    Category = table.Column<int>(type: "int", nullable: false),
                    IsAvailable = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Notes = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassroomEquipment", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ClassroomEquipment_Classrooms_ClassroomId",
                        column: x => x.ClassroomId,
                        principalTable: "Classrooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "ClassroomRepairTickets",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ClassroomId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ClassroomEquipmentId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Category = table.Column<int>(type: "int", nullable: false),
                    FaultItem = table.Column<string>(type: "varchar(80)", maxLength: 80, nullable: false),
                    Description = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false),
                    ReporterName = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: false),
                    ReporterContact = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    ReporterUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    AssignedToUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    AssignedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    AssignedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    StartedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CompletedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    RepairResult = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: true),
                    InitialTeacherNotifiedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    EscalationTeacherNotifiedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ClassroomRepairTickets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ClassroomRepairTickets_AspNetUsers_AssignedByUserId",
                        column: x => x.AssignedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ClassroomRepairTickets_AspNetUsers_AssignedToUserId",
                        column: x => x.AssignedToUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ClassroomRepairTickets_AspNetUsers_ReporterUserId",
                        column: x => x.ReporterUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ClassroomRepairTickets_ClassroomEquipment_ClassroomEquipment~",
                        column: x => x.ClassroomEquipmentId,
                        principalTable: "ClassroomEquipment",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_ClassroomRepairTickets_Classrooms_ClassroomId",
                        column: x => x.ClassroomId,
                        principalTable: "Classrooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_ClassroomEquipment_ClassroomId_IsAvailable",
                table: "ClassroomEquipment",
                columns: new[] { "ClassroomId", "IsAvailable" });

            migrationBuilder.CreateIndex(
                name: "IX_ClassroomRepairTickets_AssignedByUserId",
                table: "ClassroomRepairTickets",
                column: "AssignedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ClassroomRepairTickets_AssignedToUserId",
                table: "ClassroomRepairTickets",
                column: "AssignedToUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ClassroomRepairTickets_ClassroomEquipmentId",
                table: "ClassroomRepairTickets",
                column: "ClassroomEquipmentId");

            migrationBuilder.CreateIndex(
                name: "IX_ClassroomRepairTickets_ClassroomId_Status",
                table: "ClassroomRepairTickets",
                columns: new[] { "ClassroomId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ClassroomRepairTickets_ReporterUserId",
                table: "ClassroomRepairTickets",
                column: "ReporterUserId");

            migrationBuilder.CreateIndex(
                name: "IX_ClassroomRepairTickets_Status_EscalationTeacherNotifiedAt",
                table: "ClassroomRepairTickets",
                columns: new[] { "Status", "EscalationTeacherNotifiedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ClassroomRepairTickets");

            migrationBuilder.DropTable(
                name: "ClassroomEquipment");

            migrationBuilder.DropColumn(
                name: "AvailabilityStatus",
                table: "Classrooms");
        }
    }
}
