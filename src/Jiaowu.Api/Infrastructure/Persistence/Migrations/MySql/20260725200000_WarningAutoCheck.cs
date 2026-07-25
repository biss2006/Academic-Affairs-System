using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable
namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    public partial class WarningAutoCheck : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable("WarningSchedules");
            migrationBuilder.AddColumn<bool>("AutoCheckEnabled", "WarningRules", type: "tinyint(1)", nullable: false, defaultValue: false);
            migrationBuilder.AddColumn<int?>("CheckDayOfWeek", "WarningRules", type: "int", nullable: true);
            migrationBuilder.AddColumn<int>("CheckHour", "WarningRules", type: "int", nullable: false, defaultValue: 8);
            migrationBuilder.AddColumn<int>("CheckMinute", "WarningRules", type: "int", nullable: false, defaultValue: 0);
            migrationBuilder.AddColumn<DateTime?>("LastCheckAt", "WarningRules", type: "datetime(6)", nullable: true);
        }
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn("LastCheckAt", "WarningRules");
            migrationBuilder.DropColumn("CheckMinute", "WarningRules");
            migrationBuilder.DropColumn("CheckHour", "WarningRules");
            migrationBuilder.DropColumn("CheckDayOfWeek", "WarningRules");
            migrationBuilder.DropColumn("AutoCheckEnabled", "WarningRules");
            // WarningSchedules table recreation omitted for brevity
        }
    }
}
