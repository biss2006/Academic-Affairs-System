using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

public partial class CampusRegistrationPayments : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // MySQL DDL is not transactional. IF NOT EXISTS makes a retry safe when
        // an earlier attempt created this first table but failed later in the migration.
        migrationBuilder.Sql("""
            CREATE TABLE IF NOT EXISTS `CampusRegistrationProjects` (
                `Id` char(36) NOT NULL, `Code` varchar(40) NOT NULL, `Name` varchar(120) NOT NULL,
                `Description` varchar(2000) NULL, `CollegeId` char(36) NULL,
                `RegistrationStartsAt` datetime(6) NOT NULL, `RegistrationEndsAt` datetime(6) NOT NULL,
                `Capacity` int NOT NULL, `FeeAmount` decimal(10,2) NOT NULL, `RequiresReview` tinyint(1) NOT NULL,
                `Status` int NOT NULL, `ContactName` varchar(50) NULL, `ContactPhone` varchar(30) NULL,
                `Notes` varchar(500) NULL, `CreatedByUserId` char(36) NOT NULL,
                `CreatedAt` datetime(6) NOT NULL, `UpdatedAt` datetime(6) NOT NULL,
                PRIMARY KEY (`Id`),
                CONSTRAINT `FK_CRP_College` FOREIGN KEY (`CollegeId`) REFERENCES `Colleges` (`Id`) ON DELETE SET NULL,
                CONSTRAINT `FK_CRP_Creator` FOREIGN KEY (`CreatedByUserId`) REFERENCES `AspNetUsers` (`Id`) ON DELETE RESTRICT
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
            """);
        migrationBuilder.CreateTable(name: "CampusRegistrationApplications", columns: table => new
        {
            Id = table.Column<Guid>(type: "char(36)", nullable: false), ProjectId = table.Column<Guid>(type: "char(36)", nullable: false), StudentId = table.Column<Guid>(type: "char(36)", nullable: false), Status = table.Column<int>(type: "int", nullable: false), ApplicantNote = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true), ReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true), ReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true), ReviewComment = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true), ConfirmedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true), CancelledAt = table.Column<DateTime>(type: "datetime(6)", nullable: true), CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false), UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
        }, constraints: table => { table.PrimaryKey("PK_CampusRegistrationApplications", x => x.Id); table.ForeignKey("FK_CRA_Project", x => x.ProjectId, "CampusRegistrationProjects", "Id", onDelete: ReferentialAction.Cascade); table.ForeignKey("FK_CRA_Student", x => x.StudentId, "Students", "Id", onDelete: ReferentialAction.Restrict); table.ForeignKey("FK_CRA_Reviewer", x => x.ReviewedByUserId, "AspNetUsers", "Id", onDelete: ReferentialAction.SetNull); }).Annotation("MySQL:Charset", "utf8mb4");
        migrationBuilder.CreateTable(name: "CampusPaymentOrders", columns: table => new
        {
            Id = table.Column<Guid>(type: "char(36)", nullable: false), ApplicationId = table.Column<Guid>(type: "char(36)", nullable: false), OrderNumber = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false), Amount = table.Column<decimal>(type: "decimal(10,2)", nullable: false), PaymentMethod = table.Column<int>(type: "int", nullable: false), Status = table.Column<int>(type: "int", nullable: false), ConfirmedByUserId = table.Column<Guid>(type: "char(36)", nullable: true), ConfirmedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true), ReferenceNumber = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true), Note = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true), CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false), UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
        }, constraints: table => { table.PrimaryKey("PK_CampusPaymentOrders", x => x.Id); table.ForeignKey("FK_CPO_Application", x => x.ApplicationId, "CampusRegistrationApplications", "Id", onDelete: ReferentialAction.Cascade); table.ForeignKey("FK_CPO_Confirmer", x => x.ConfirmedByUserId, "AspNetUsers", "Id", onDelete: ReferentialAction.SetNull); }).Annotation("MySQL:Charset", "utf8mb4");
        migrationBuilder.CreateIndex(name: "IX_CampusRegistrationProjects_Code", table: "CampusRegistrationProjects", column: "Code", unique: true); migrationBuilder.CreateIndex(name: "IX_CampusRegistrationProjects_CollegeId_Status_RegistrationEndsAt", table: "CampusRegistrationProjects", columns: new[] { "CollegeId", "Status", "RegistrationEndsAt" }); migrationBuilder.CreateIndex(name: "IX_CampusRegistrationProjects_CreatedByUserId", table: "CampusRegistrationProjects", column: "CreatedByUserId"); migrationBuilder.CreateIndex(name: "IX_CampusRegistrationApplications_ProjectId_StudentId", table: "CampusRegistrationApplications", columns: new[] { "ProjectId", "StudentId" }, unique: true); migrationBuilder.CreateIndex(name: "IX_CampusRegistrationApplications_ProjectId_Status_CreatedAt", table: "CampusRegistrationApplications", columns: new[] { "ProjectId", "Status", "CreatedAt" }); migrationBuilder.CreateIndex(name: "IX_CampusRegistrationApplications_StudentId", table: "CampusRegistrationApplications", column: "StudentId"); migrationBuilder.CreateIndex(name: "IX_CampusRegistrationApplications_ReviewedByUserId", table: "CampusRegistrationApplications", column: "ReviewedByUserId"); migrationBuilder.CreateIndex(name: "IX_CampusPaymentOrders_ApplicationId", table: "CampusPaymentOrders", column: "ApplicationId", unique: true); migrationBuilder.CreateIndex(name: "IX_CampusPaymentOrders_OrderNumber", table: "CampusPaymentOrders", column: "OrderNumber", unique: true); migrationBuilder.CreateIndex(name: "IX_CampusPaymentOrders_Status_CreatedAt", table: "CampusPaymentOrders", columns: new[] { "Status", "CreatedAt" }); migrationBuilder.CreateIndex(name: "IX_CampusPaymentOrders_ConfirmedByUserId", table: "CampusPaymentOrders", column: "ConfirmedByUserId");
    }
    protected override void Down(MigrationBuilder migrationBuilder) { migrationBuilder.DropTable(name: "CampusPaymentOrders"); migrationBuilder.DropTable(name: "CampusRegistrationApplications"); migrationBuilder.DropTable(name: "CampusRegistrationProjects"); }
}
