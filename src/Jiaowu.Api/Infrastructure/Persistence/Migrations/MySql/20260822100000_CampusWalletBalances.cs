using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

public partial class CampusWalletBalances : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(name: "CampusWalletAccounts", columns: table => new { Id = table.Column<Guid>(type: "char(36)", nullable: false), StudentId = table.Column<Guid>(type: "char(36)", nullable: false), Balance = table.Column<decimal>(type: "decimal(10,2)", nullable: false), CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false), UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false) }, constraints: table => { table.PrimaryKey("PK_CampusWalletAccounts", x => x.Id); table.ForeignKey("FK_CampusWalletAccounts_Students_StudentId", x => x.StudentId, "Students", "Id", onDelete: ReferentialAction.Restrict); }).Annotation("MySQL:Charset", "utf8mb4");
        migrationBuilder.CreateTable(name: "CampusWalletTransactions", columns: table => new { Id = table.Column<Guid>(type: "char(36)", nullable: false), WalletAccountId = table.Column<Guid>(type: "char(36)", nullable: false), Amount = table.Column<decimal>(type: "decimal(10,2)", nullable: false), BalanceAfter = table.Column<decimal>(type: "decimal(10,2)", nullable: false), Type = table.Column<int>(type: "int", nullable: false), Reason = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false), PaymentOrderId = table.Column<Guid>(type: "char(36)", nullable: true), OperatedByUserId = table.Column<Guid>(type: "char(36)", nullable: true), CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false), UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false) }, constraints: table => { table.PrimaryKey("PK_CampusWalletTransactions", x => x.Id); table.ForeignKey("FK_CampusWalletTransactions_CampusWalletAccounts_WalletAccountId", x => x.WalletAccountId, "CampusWalletAccounts", "Id", onDelete: ReferentialAction.Cascade); table.ForeignKey("FK_CampusWalletTransactions_CampusPaymentOrders_PaymentOrderId", x => x.PaymentOrderId, "CampusPaymentOrders", "Id", onDelete: ReferentialAction.Restrict); table.ForeignKey("FK_CampusWalletTransactions_AspNetUsers_OperatedByUserId", x => x.OperatedByUserId, "AspNetUsers", "Id", onDelete: ReferentialAction.SetNull); }).Annotation("MySQL:Charset", "utf8mb4");
        migrationBuilder.CreateIndex(name: "IX_CampusWalletAccounts_StudentId", table: "CampusWalletAccounts", column: "StudentId", unique: true); migrationBuilder.CreateIndex(name: "IX_CampusWalletTransactions_WalletAccountId_CreatedAt", table: "CampusWalletTransactions", columns: new[] { "WalletAccountId", "CreatedAt" }); migrationBuilder.CreateIndex(name: "IX_CampusWalletTransactions_PaymentOrderId", table: "CampusWalletTransactions", column: "PaymentOrderId", unique: true); migrationBuilder.CreateIndex(name: "IX_CampusWalletTransactions_OperatedByUserId", table: "CampusWalletTransactions", column: "OperatedByUserId");
    }
    protected override void Down(MigrationBuilder migrationBuilder) { migrationBuilder.DropTable(name: "CampusWalletTransactions"); migrationBuilder.DropTable(name: "CampusWalletAccounts"); }
}
