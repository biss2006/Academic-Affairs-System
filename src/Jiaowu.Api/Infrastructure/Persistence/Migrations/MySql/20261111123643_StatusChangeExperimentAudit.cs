using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class StatusChangeExperimentAudit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CancelledByUserId",
                table: "StudentStatusChangeExperimentEffects",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Reason",
                table: "StudentStatusChangeExperimentEffects",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "CancelledByUserId",
                table: "StudentStatusChangeExperimentEffects");

            migrationBuilder.DropColumn(
                name: "Reason",
                table: "StudentStatusChangeExperimentEffects");
        }
    }
}
