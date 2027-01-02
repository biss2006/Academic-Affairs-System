using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20270102041515_TeachingIssueNotes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "TeachingIssueNotes",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                TeachingTaskId = table.Column<Guid>(type: "char(36)", nullable: false),
                Kind = table.Column<string>(type: "varchar(32)", maxLength: 32, nullable: false),
                OperatorId = table.Column<Guid>(type: "char(36)", nullable: false),
                Content = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TeachingIssueNotes", x => x.Id);
                table.ForeignKey(
                    name: "FK_TeachingIssueNotes_TeachingTasks_TeachingTaskId",
                    column: x => x.TeachingTaskId,
                    principalTable: "TeachingTasks",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_TeachingIssueNotes_TeachingTaskId_Kind_CreatedAt",
            table: "TeachingIssueNotes",
            columns: new[] { "TeachingTaskId", "Kind", "CreatedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "TeachingIssueNotes");
    }
}
