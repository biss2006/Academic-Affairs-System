using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class ModelSnapshotSynchronization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // The preceding hand-authored production migrations already create
            // these objects. This migration only establishes the matching EF
            // model snapshot, preventing EF from treating them as pending.
            // Intentionally no DDL.
            return;
/*
            migrationBuilder.CreateTable(
                name: "CampusRegistrationProjects",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    Code = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    Name = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false),
                    Description = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: true),
                    CollegeId = table.Column<Guid>(type: "char(36)", nullable: true),
                    RegistrationStartsAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    RegistrationEndsAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    Capacity = table.Column<int>(type: "int", nullable: false),
                    FeeAmount = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    RequiresReview = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ContactName = table.Column<string>(type: "varchar(50)", maxLength: 50, nullable: true),
                    ContactPhone = table.Column<string>(type: "varchar(30)", maxLength: 30, nullable: true),
                    Notes = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CampusRegistrationProjects", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CampusRegistrationProjects_AspNetUsers_CreatedByUserId",
                        column: x => x.CreatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CampusRegistrationProjects_Colleges_CollegeId",
                        column: x => x.CollegeId,
                        principalTable: "Colleges",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "CampusWalletAccounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Balance = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CampusWalletAccounts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CampusWalletAccounts_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "TuitionBills",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    AcademicTermId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    BaseTuition = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    AccommodationFee = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    CreditCount = table.Column<decimal>(type: "decimal(8,2)", precision: 8, scale: 2, nullable: false),
                    CreditFee = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    ReconciliationAdjustment = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    BasePaid = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    AccommodationPaid = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    CreditPaid = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    AdjustmentPaid = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TuitionBills", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TuitionBills_AcademicTerms_AcademicTermId",
                        column: x => x.AcademicTermId,
                        principalTable: "AcademicTerms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_TuitionBills_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "TuitionTermSettings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    AcademicTermId = table.Column<Guid>(type: "char(36)", nullable: false),
                    CreditUnitPrice = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CreditsLockedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreditsLockedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TuitionTermSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TuitionTermSettings_AcademicTerms_AcademicTermId",
                        column: x => x.AcademicTermId,
                        principalTable: "AcademicTerms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "CampusRegistrationApplications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ProjectId = table.Column<Guid>(type: "char(36)", nullable: false),
                    StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ApplicantNote = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    ReviewedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    ReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ReviewComment = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    ConfirmedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CancelledAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CampusRegistrationApplications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CampusRegistrationApplications_AspNetUsers_ReviewedByUserId",
                        column: x => x.ReviewedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_CampusRegistrationApplications_CampusRegistrationProjects_Pr~",
                        column: x => x.ProjectId,
                        principalTable: "CampusRegistrationProjects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CampusRegistrationApplications_Students_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Students",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "TuitionPayments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    TuitionBillId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Item = table.Column<int>(type: "int", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    Method = table.Column<int>(type: "int", nullable: false),
                    ReferenceNumber = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    ConfirmedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ConfirmedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TuitionPayments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TuitionPayments_TuitionBills_TuitionBillId",
                        column: x => x.TuitionBillId,
                        principalTable: "TuitionBills",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "CampusPaymentOrders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    ApplicationId = table.Column<Guid>(type: "char(36)", nullable: false),
                    OrderNumber = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    PaymentMethod = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    ConfirmedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    ConfirmedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    ReferenceNumber = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: true),
                    Note = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CampusPaymentOrders", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CampusPaymentOrders_AspNetUsers_ConfirmedByUserId",
                        column: x => x.ConfirmedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_CampusPaymentOrders_CampusRegistrationApplications_Applicati~",
                        column: x => x.ApplicationId,
                        principalTable: "CampusRegistrationApplications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "CampusWalletTransactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    WalletAccountId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Amount = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    BalanceAfter = table.Column<decimal>(type: "decimal(10,2)", precision: 10, scale: 2, nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                    PaymentOrderId = table.Column<Guid>(type: "char(36)", nullable: true),
                    OperatedByUserId = table.Column<Guid>(type: "char(36)", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CampusWalletTransactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CampusWalletTransactions_AspNetUsers_OperatedByUserId",
                        column: x => x.OperatedByUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_CampusWalletTransactions_CampusPaymentOrders_PaymentOrderId",
                        column: x => x.PaymentOrderId,
                        principalTable: "CampusPaymentOrders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_CampusWalletTransactions_CampusWalletAccounts_WalletAccountId",
                        column: x => x.WalletAccountId,
                        principalTable: "CampusWalletAccounts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_CampusPaymentOrders_ApplicationId",
                table: "CampusPaymentOrders",
                column: "ApplicationId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CampusPaymentOrders_ConfirmedByUserId",
                table: "CampusPaymentOrders",
                column: "ConfirmedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CampusPaymentOrders_OrderNumber",
                table: "CampusPaymentOrders",
                column: "OrderNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CampusPaymentOrders_Status_CreatedAt",
                table: "CampusPaymentOrders",
                columns: new[] { "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CampusRegistrationApplications_ProjectId_Status_CreatedAt",
                table: "CampusRegistrationApplications",
                columns: new[] { "ProjectId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CampusRegistrationApplications_ProjectId_StudentId",
                table: "CampusRegistrationApplications",
                columns: new[] { "ProjectId", "StudentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CampusRegistrationApplications_ReviewedByUserId",
                table: "CampusRegistrationApplications",
                column: "ReviewedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CampusRegistrationApplications_StudentId",
                table: "CampusRegistrationApplications",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_CampusRegistrationProjects_Code",
                table: "CampusRegistrationProjects",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CampusRegistrationProjects_CollegeId_Status_RegistrationEnds~",
                table: "CampusRegistrationProjects",
                columns: new[] { "CollegeId", "Status", "RegistrationEndsAt" });

            migrationBuilder.CreateIndex(
                name: "IX_CampusRegistrationProjects_CreatedByUserId",
                table: "CampusRegistrationProjects",
                column: "CreatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CampusWalletAccounts_StudentId",
                table: "CampusWalletAccounts",
                column: "StudentId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CampusWalletTransactions_OperatedByUserId",
                table: "CampusWalletTransactions",
                column: "OperatedByUserId");

            migrationBuilder.CreateIndex(
                name: "IX_CampusWalletTransactions_PaymentOrderId",
                table: "CampusWalletTransactions",
                column: "PaymentOrderId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CampusWalletTransactions_WalletAccountId_CreatedAt",
                table: "CampusWalletTransactions",
                columns: new[] { "WalletAccountId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TuitionBills_AcademicTermId_StudentId",
                table: "TuitionBills",
                columns: new[] { "AcademicTermId", "StudentId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TuitionBills_StudentId",
                table: "TuitionBills",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_TuitionPayments_TuitionBillId_Item_CreatedAt",
                table: "TuitionPayments",
                columns: new[] { "TuitionBillId", "Item", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TuitionTermSettings_AcademicTermId",
                table: "TuitionTermSettings",
                column: "AcademicTermId",
                unique: true);
*/
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // This is a snapshot baseline and must not remove live schema.
            return;
/*
            migrationBuilder.DropTable(
                name: "CampusWalletTransactions");

            migrationBuilder.DropTable(
                name: "TuitionPayments");

            migrationBuilder.DropTable(
                name: "TuitionTermSettings");

            migrationBuilder.DropTable(
                name: "CampusPaymentOrders");

            migrationBuilder.DropTable(
                name: "CampusWalletAccounts");

            migrationBuilder.DropTable(
                name: "TuitionBills");

            migrationBuilder.DropTable(
                name: "CampusRegistrationApplications");

            migrationBuilder.DropTable(
                name: "CampusRegistrationProjects");
*/
        }
    }
}
