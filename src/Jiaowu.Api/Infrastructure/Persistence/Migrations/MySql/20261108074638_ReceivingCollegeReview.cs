using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class ReceivingCollegeReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ReceivingCollegeId",
                table: "StudentStatusChanges",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReceivingCollegeReviewComment",
                table: "StudentStatusChanges",
                type: "varchar(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReceivingCollegeReviewedAt",
                table: "StudentStatusChanges",
                type: "datetime(6)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReceivingCollegeReviewerId",
                table: "StudentStatusChanges",
                type: "char(36)",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ReceivingCollegeId",
                table: "StudentStatusChanges");

            migrationBuilder.DropColumn(
                name: "ReceivingCollegeReviewComment",
                table: "StudentStatusChanges");

            migrationBuilder.DropColumn(
                name: "ReceivingCollegeReviewedAt",
                table: "StudentStatusChanges");

            migrationBuilder.DropColumn(
                name: "ReceivingCollegeReviewerId",
                table: "StudentStatusChanges");
        }
    }
}
