using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261114070821_ApprovalAttachments : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ApprovalAttachmentPolicies",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                ApprovalType = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                AllowedExtensions = table.Column<string>(type: "varchar(500)", maxLength: 500, nullable: false),
                MaxFileBytes = table.Column<long>(type: "bigint", nullable: false),
                MaxFileCount = table.Column<int>(type: "int", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ApprovalAttachmentPolicies", x => x.Id);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateTable(
            name: "ApprovalAttachments",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                ApprovalType = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                ApprovalId = table.Column<Guid>(type: "char(36)", nullable: false),
                UploadedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                FileName = table.Column<string>(type: "varchar(255)", maxLength: 255, nullable: false),
                StorageProvider = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                StorageKey = table.Column<string>(type: "varchar(80)", maxLength: 80, nullable: false),
                Length = table.Column<long>(type: "bigint", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ApprovalAttachments", x => x.Id);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateTable(
            name: "ApprovalAttachmentStorageSettings",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                Provider = table.Column<string>(type: "varchar(16)", maxLength: 16, nullable: false),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ApprovalAttachmentStorageSettings", x => x.Id);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_ApprovalAttachmentPolicies_ApprovalType",
            table: "ApprovalAttachmentPolicies",
            column: "ApprovalType",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_ApprovalAttachments_ApprovalType_ApprovalId",
            table: "ApprovalAttachments",
            columns: new[] { "ApprovalType", "ApprovalId" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "ApprovalAttachmentPolicies");

        migrationBuilder.DropTable(
            name: "ApprovalAttachments");

        migrationBuilder.DropTable(
            name: "ApprovalAttachmentStorageSettings");
    }
}
