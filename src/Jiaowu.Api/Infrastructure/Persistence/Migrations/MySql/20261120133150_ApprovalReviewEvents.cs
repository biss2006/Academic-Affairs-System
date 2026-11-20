using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261120133150_ApprovalReviewEvents : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ApprovalReviewEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                Type = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                ApprovalId = table.Column<Guid>(type: "char(36)", nullable: false),
                SecondaryId = table.Column<Guid>(type: "char(36)", nullable: true),
                ReviewerUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                ReviewedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                Approved = table.Column<bool>(type: "tinyint(1)", nullable: false),
                Comment = table.Column<string>(type: "longtext", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ApprovalReviewEvents", x => x.Id);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_ApprovalReviewEvents_ReviewerUserId_ReviewedAt",
            table: "ApprovalReviewEvents",
            columns: new[] { "ReviewerUserId", "ReviewedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_ApprovalReviewEvents_Type_ApprovalId_SecondaryId",
            table: "ApprovalReviewEvents",
            columns: new[] { "Type", "ApprovalId", "SecondaryId" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ApprovalReviewEvents");
    }
}
