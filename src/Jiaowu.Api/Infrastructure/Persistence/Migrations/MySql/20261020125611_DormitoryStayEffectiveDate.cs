using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class DormitoryStayEffectiveDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "EffectiveDate",
                table: "DormitoryStayHistories",
                type: "date",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_DormitoryStayHistories_StudentId_EffectiveDate",
                table: "DormitoryStayHistories",
                columns: new[] { "StudentId", "EffectiveDate" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DormitoryStayHistories_StudentId_EffectiveDate",
                table: "DormitoryStayHistories");

            migrationBuilder.DropColumn(
                name: "EffectiveDate",
                table: "DormitoryStayHistories");
        }
    }
}
