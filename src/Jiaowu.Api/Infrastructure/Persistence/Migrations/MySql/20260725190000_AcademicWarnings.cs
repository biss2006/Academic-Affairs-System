using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    public partial class AcademicWarnings : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable("WarningRules", table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                Type = table.Column<int>(type: "int", nullable: false),
                Name = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                Threshold = table.Column<decimal>(type: "decimal(7,2)", precision: 7, scale: 2, nullable: false),
                IsEnabled = table.Column<bool>(type: "tinyint(1)", nullable: false),
                NotifyStudent = table.Column<bool>(type: "tinyint(1)", nullable: false),
                NotifyCounselor = table.Column<bool>(type: "tinyint(1)", nullable: false),
                AcademicTermId = table.Column<Guid>(type: "char(36)", nullable: false),
                Description = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            }, constraints: t => { t.PrimaryKey("PK_WarningRules", x => x.Id); t.ForeignKey("FK_WarningRules_AcademicTerms", x => x.AcademicTermId, "AcademicTerms", "Id", onDelete: ReferentialAction.Cascade); });
            migrationBuilder.CreateIndex("IX_WarningRules_AcademicTermId_Type", "WarningRules", new[] { "AcademicTermId", "Type" }, unique: true);

            migrationBuilder.CreateTable("WarningRecords", table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                Type = table.Column<int>(type: "int", nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                TriggerValue = table.Column<decimal>(type: "decimal(7,2)", precision: 7, scale: 2, nullable: false),
                Detail = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                AcknowledgedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                AcknowledgeComment = table.Column<string>(type: "varchar(300)", maxLength: 300, nullable: true),
                AcademicTermId = table.Column<Guid>(type: "char(36)", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            }, constraints: t => { t.PrimaryKey("PK_WarningRecords", x => x.Id); t.ForeignKey("FK_WarningRecords_Students", x => x.StudentId, "Students", "Id", onDelete: ReferentialAction.Restrict); });
            migrationBuilder.CreateIndex("IX_WarningRecords_StudentId_AcademicTermId_Type", "WarningRecords", new[] { "StudentId", "AcademicTermId", "Type" }, unique: true);
            migrationBuilder.CreateIndex("IX_WarningRecords_Status", "WarningRecords", "Status");
        }
        protected override void Down(MigrationBuilder migrationBuilder) { migrationBuilder.DropTable("WarningRecords"); migrationBuilder.DropTable("WarningRules"); }
    }
}
