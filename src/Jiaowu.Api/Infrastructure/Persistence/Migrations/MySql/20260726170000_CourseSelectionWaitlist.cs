using Jiaowu.Api.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

[DbContext(typeof(AppDbContext))]
[Migration("20260726170000_CourseSelectionWaitlist")]
public partial class CourseSelectionWaitlist : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "WaitlistedAt",
            table: "CourseEnrollments",
            type: "datetime(6)",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_CourseEnrollments_CourseSelectionOfferingId_Status_WaitlistedAt",
            table: "CourseEnrollments",
            columns: new[] { "CourseSelectionOfferingId", "Status", "WaitlistedAt" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_CourseEnrollments_CourseSelectionOfferingId_Status_WaitlistedAt",
            table: "CourseEnrollments");

        migrationBuilder.DropColumn(
            name: "WaitlistedAt",
            table: "CourseEnrollments");
    }
}
