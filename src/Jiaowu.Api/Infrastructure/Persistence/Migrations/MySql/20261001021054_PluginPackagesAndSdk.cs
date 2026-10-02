using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class PluginPackagesAndSdk : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "PluginMigrationHistory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    PluginId = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    MigrationId = table.Column<string>(type: "varchar(120)", maxLength: 120, nullable: false),
                    AppliedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PluginMigrationHistory", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "PluginPackageReleases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    PluginId = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    Name = table.Column<string>(type: "varchar(160)", maxLength: 160, nullable: false),
                    Description = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    Category = table.Column<string>(type: "varchar(80)", maxLength: 80, nullable: false),
                    Version = table.Column<string>(type: "varchar(40)", maxLength: 40, nullable: false),
                    PublisherId = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                    HostApiVersion = table.Column<string>(type: "varchar(20)", maxLength: 20, nullable: false),
                    Sha256 = table.Column<string>(type: "varchar(64)", maxLength: 64, nullable: false),
                    ManifestJson = table.Column<string>(type: "longtext", nullable: false),
                    PackageContent = table.Column<byte[]>(type: "longblob", nullable: false),
                    Signature = table.Column<byte[]>(type: "longblob", nullable: false),
                    Status = table.Column<int>(type: "int", nullable: false),
                    CreatedByUserId = table.Column<string>(type: "varchar(450)", maxLength: 450, nullable: true),
                    ActivationRequestedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                    FailureMessage = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PluginPackageReleases", x => x.Id);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_PluginMigrationHistory_PluginId_MigrationId",
                table: "PluginMigrationHistory",
                columns: new[] { "PluginId", "MigrationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PluginPackageReleases_PluginId_Status",
                table: "PluginPackageReleases",
                columns: new[] { "PluginId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_PluginPackageReleases_PluginId_Version",
                table: "PluginPackageReleases",
                columns: new[] { "PluginId", "Version" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PluginMigrationHistory");

            migrationBuilder.DropTable(
                name: "PluginPackageReleases");
        }
    }
}
