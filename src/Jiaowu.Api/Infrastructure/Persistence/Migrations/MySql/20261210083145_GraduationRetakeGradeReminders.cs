using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261210083145_GraduationRetakeGradeReminders : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GraduationRetakeGradeReminders",
            columns: table => new
            {
                GraduationAuditBatchId = table.Column<Guid>(type: "char(36)", nullable: false),
                AcademicTermId = table.Column<Guid>(type: "char(36)", nullable: false),
                SendAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                ProcessedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                NotificationCount = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GraduationRetakeGradeReminders", x => x.GraduationAuditBatchId);
                table.ForeignKey(
                    name: "FK_GraduationRetakeGradeReminders_AcademicTerms_AcademicTermId",
                    column: x => x.AcademicTermId,
                    principalTable: "AcademicTerms",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_GraduationRetakeGradeReminders_GraduationAuditBatches_Gradua~",
                    column: x => x.GraduationAuditBatchId,
                    principalTable: "GraduationAuditBatches",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_GraduationRetakeGradeReminders_AcademicTermId",
            table: "GraduationRetakeGradeReminders",
            column: "AcademicTermId");

        migrationBuilder.CreateIndex(
            name: "IX_GraduationRetakeGradeReminders_ProcessedAt_SendAt",
            table: "GraduationRetakeGradeReminders",
            columns: new[] { "ProcessedAt", "SendAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "GraduationRetakeGradeReminders");
    }
}
