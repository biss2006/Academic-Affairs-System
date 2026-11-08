using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class StatusChangeClassTransition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "OriginalClassId",
                table: "StudentStatusChanges",
                type: "char(36)",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "TargetClassId",
                table: "StudentStatusChanges",
                type: "char(36)",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_StudentStatusChanges_OriginalClassId",
                table: "StudentStatusChanges",
                column: "OriginalClassId");

            migrationBuilder.CreateIndex(
                name: "IX_StudentStatusChanges_TargetClassId",
                table: "StudentStatusChanges",
                column: "TargetClassId");

            migrationBuilder.AddForeignKey(
                name: "FK_StudentStatusChanges_AdministrativeClasses_OriginalClassId",
                table: "StudentStatusChanges",
                column: "OriginalClassId",
                principalTable: "AdministrativeClasses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_StudentStatusChanges_AdministrativeClasses_TargetClassId",
                table: "StudentStatusChanges",
                column: "TargetClassId",
                principalTable: "AdministrativeClasses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_StudentStatusChanges_AdministrativeClasses_OriginalClassId",
                table: "StudentStatusChanges");

            migrationBuilder.DropForeignKey(
                name: "FK_StudentStatusChanges_AdministrativeClasses_TargetClassId",
                table: "StudentStatusChanges");

            migrationBuilder.DropIndex(
                name: "IX_StudentStatusChanges_OriginalClassId",
                table: "StudentStatusChanges");

            migrationBuilder.DropIndex(
                name: "IX_StudentStatusChanges_TargetClassId",
                table: "StudentStatusChanges");

            migrationBuilder.DropColumn(
                name: "OriginalClassId",
                table: "StudentStatusChanges");

            migrationBuilder.DropColumn(
                name: "TargetClassId",
                table: "StudentStatusChanges");
        }
    }
}
