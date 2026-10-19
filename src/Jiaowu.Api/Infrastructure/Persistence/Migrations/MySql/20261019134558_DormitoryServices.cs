using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class DormitoryServices : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DormitoryAllocationBatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false),
                    Mode = table.Column<int>(type: "int", nullable: false),
                    RequestedCount = table.Column<int>(type: "int", nullable: false),
                    AssignedCount = table.Column<int>(type: "int", nullable: false),
                    CreatedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DormitoryAllocationBatches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DormitoryAllocationBatches_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DormitoryBuildings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Code = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    Name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    CampusId = table.Column<Guid>(type: "char(36)", nullable: true),
                    FloorCount = table.Column<int>(type: "int", nullable: false),
                    GenderPolicy = table.Column<int>(type: "int", nullable: false),
                    IsEnabled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Notes = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DormitoryBuildings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DormitoryBuildings_Campuses_CampusId",
                        column: x => x.CampusId,
                        principalTable: "Campuses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DormitoryHygieneBatches",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Name = table.Column<string>(type: "varchar(150)", maxLength: 150, nullable: false),
                    InspectionDate = table.Column<DateTime>(type: "date", nullable: false),
                    Inspector = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    Status = table.Column<int>(type: "int", nullable: false),
                    PublicationCount = table.Column<int>(type: "int", nullable: false),
                    PublishedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DormitoryHygieneBatches", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DormitoryRooms",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    DormitoryBuildingId = table.Column<Guid>(type: "char(36)", nullable: false),
                    RoomNumber = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: false),
                    Floor = table.Column<int>(type: "int", nullable: false),
                    GenderPolicy = table.Column<int>(type: "int", nullable: false),
                    IsEnabled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Notes = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DormitoryRooms", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DormitoryRooms_DormitoryBuildings_DormitoryBuildingId",
                        column: x => x.DormitoryBuildingId,
                        principalTable: "DormitoryBuildings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DormitoryApplications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    CurrentBedId = table.Column<Guid>(type: "char(36)", nullable: true),
                    PreferredBuildingId = table.Column<Guid>(type: "char(36)", nullable: true),
                    PreferredRoomId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Reason = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    SubmittedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CounselorReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    CounselorReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CounselorComment = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    FinalReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    FinalReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    FinalComment = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    TargetBedId = table.Column<Guid>(type: "char(36)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DormitoryApplications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DormitoryApplications_DormitoryBuildings_PreferredBuildingId",
                        column: x => x.PreferredBuildingId,
                        principalTable: "DormitoryBuildings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_DormitoryApplications_DormitoryRooms_PreferredRoomId",
                        column: x => x.PreferredRoomId,
                        principalTable: "DormitoryRooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_DormitoryApplications_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DormitoryBeds",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    DormitoryRoomId = table.Column<Guid>(type: "char(36)", nullable: false),
                    BedNumber = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    IsEnabled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DormitoryBeds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DormitoryBeds_DormitoryRooms_DormitoryRoomId",
                        column: x => x.DormitoryRoomId,
                        principalTable: "DormitoryRooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DormitoryHygieneScores",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    DormitoryHygieneBatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                    DormitoryRoomId = table.Column<Guid>(type: "char(36)", nullable: false),
                    FloorScore = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: false),
                    BeddingScore = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: false),
                    BelongingsScore = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: false),
                    FacilitiesScore = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: false),
                    SafetyScore = table.Column<decimal>(type: "decimal(4,1)", precision: 4, scale: 1, nullable: false),
                    TotalScore = table.Column<decimal>(type: "decimal(5,1)", precision: 5, scale: 1, nullable: false),
                    Grade = table.Column<int>(type: "int", nullable: false),
                    Issues = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    Notes = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DormitoryHygieneScores", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DormitoryHygieneScores_DormitoryHygieneBatches_DormitoryHygi~",
                        column: x => x.DormitoryHygieneBatchId,
                        principalTable: "DormitoryHygieneBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DormitoryHygieneScores_DormitoryRooms_DormitoryRoomId",
                        column: x => x.DormitoryRoomId,
                        principalTable: "DormitoryRooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DormitoryOccupancies",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    DormitoryBedId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    CheckInDate = table.Column<DateTime>(type: "date", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DormitoryOccupancies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DormitoryOccupancies_DormitoryBeds_DormitoryBedId",
                        column: x => x.DormitoryBedId,
                        principalTable: "DormitoryBeds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DormitoryOccupancies_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "DormitoryStayHistories",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    FromBedId = table.Column<Guid>(type: "char(36)", nullable: true),
                    ToBedId = table.Column<Guid>(type: "char(36)", nullable: true),
                    Action = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    DormitoryApplicationId = table.Column<Guid>(type: "char(36)", nullable: true),
                    DormitoryAllocationBatchId = table.Column<Guid>(type: "char(36)", nullable: true),
                    OperatedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DormitoryStayHistories", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DormitoryStayHistories_DormitoryAllocationBatches_DormitoryA~",
                        column: x => x.DormitoryAllocationBatchId,
                        principalTable: "DormitoryAllocationBatches",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_DormitoryStayHistories_DormitoryBeds_FromBedId",
                        column: x => x.FromBedId,
                        principalTable: "DormitoryBeds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DormitoryStayHistories_DormitoryBeds_ToBedId",
                        column: x => x.ToBedId,
                        principalTable: "DormitoryBeds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DormitoryStayHistories_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryAllocationBatches_CreatedAt",
                table: "DormitoryAllocationBatches",
                column: "CreatedAt");

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryAllocationBatches_CreatedByUserId",
                table: "DormitoryAllocationBatches",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryApplications_PreferredBuildingId",
                table: "DormitoryApplications",
                column: "PreferredBuildingId");

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryApplications_PreferredRoomId",
                table: "DormitoryApplications",
                column: "PreferredRoomId");

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryApplications_Status_SubmittedAt",
                table: "DormitoryApplications",
                columns: new[] { "Status", "SubmittedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryApplications_StudentId_Status",
                table: "DormitoryApplications",
                columns: new[] { "StudentId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryBeds_DormitoryRoomId_BedNumber",
                table: "DormitoryBeds",
                columns: new[] { "DormitoryRoomId", "BedNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryBuildings_CampusId",
                table: "DormitoryBuildings",
                column: "CampusId");

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryBuildings_Code",
                table: "DormitoryBuildings",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryHygieneBatches_Status_InspectionDate",
                table: "DormitoryHygieneBatches",
                columns: new[] { "Status", "InspectionDate" });

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryHygieneScores_DormitoryHygieneBatchId_DormitoryRoom~",
                table: "DormitoryHygieneScores",
                columns: new[] { "DormitoryHygieneBatchId", "DormitoryRoomId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryHygieneScores_DormitoryRoomId_DormitoryHygieneBatch~",
                table: "DormitoryHygieneScores",
                columns: new[] { "DormitoryRoomId", "DormitoryHygieneBatchId" });

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryOccupancies_DormitoryBedId",
                table: "DormitoryOccupancies",
                column: "DormitoryBedId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryOccupancies_StudentId",
                table: "DormitoryOccupancies",
                column: "StudentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryRooms_DormitoryBuildingId_RoomNumber",
                table: "DormitoryRooms",
                columns: new[] { "DormitoryBuildingId", "RoomNumber" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryStayHistories_DormitoryAllocationBatchId",
                table: "DormitoryStayHistories",
                column: "DormitoryAllocationBatchId");

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryStayHistories_FromBedId",
                table: "DormitoryStayHistories",
                column: "FromBedId");

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryStayHistories_StudentId_OccurredAt",
                table: "DormitoryStayHistories",
                columns: new[] { "StudentId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryStayHistories_ToBedId",
                table: "DormitoryStayHistories",
                column: "ToBedId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DormitoryApplications");

            migrationBuilder.DropTable(
                name: "DormitoryHygieneScores");

            migrationBuilder.DropTable(
                name: "DormitoryOccupancies");

            migrationBuilder.DropTable(
                name: "DormitoryStayHistories");

            migrationBuilder.DropTable(
                name: "DormitoryHygieneBatches");

            migrationBuilder.DropTable(
                name: "DormitoryAllocationBatches");

            migrationBuilder.DropTable(
                name: "DormitoryBeds");

            migrationBuilder.DropTable(
                name: "DormitoryRooms");

            migrationBuilder.DropTable(
                name: "DormitoryBuildings");
        }
    }
}
