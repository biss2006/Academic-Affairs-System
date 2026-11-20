using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql;

/// <inheritdoc />
public partial class _20261120072635_StudentDisciplines : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "StudentDisciplines",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                StudentId = table.Column<Guid>(type: "char(36)", nullable: false),
                DisciplineType = table.Column<string>(type: "varchar(100)", maxLength: 100, nullable: false),
                Facts = table.Column<string>(type: "varchar(4000)", maxLength: 4000, nullable: false),
                Basis = table.Column<string>(type: "varchar(2000)", maxLength: 2000, nullable: false),
                DecisionNumber = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                DecisionAuthority = table.Column<string>(type: "varchar(200)", maxLength: 200, nullable: false),
                DecisionDate = table.Column<DateTime>(type: "date", nullable: false),
                EffectiveDate = table.Column<DateTime>(type: "date", nullable: false),
                State = table.Column<int>(type: "int", nullable: false),
                CreatedByUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                SubmittedAt = table.Column<DateTime>(type: "datetime(6)", nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StudentDisciplines", x => x.Id);
                table.ForeignKey(
                    name: "FK_StudentDisciplines_Students_StudentId",
                    column: x => x.StudentId,
                    principalTable: "Students",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateTable(
            name: "StudentDisciplineEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                StudentDisciplineId = table.Column<Guid>(type: "char(36)", nullable: false),
                FromState = table.Column<int>(type: "int", nullable: false),
                ToState = table.Column<int>(type: "int", nullable: false),
                ActorUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                OccurredAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                Comment = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: true),
                CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StudentDisciplineEvents", x => x.Id);
                table.ForeignKey(
                    name: "FK_StudentDisciplineEvents_StudentDisciplines_StudentDiscipline~",
                    column: x => x.StudentDisciplineId,
                    principalTable: "StudentDisciplines",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            })
            .Annotation("MySQL:Charset", "utf8mb4");

        migrationBuilder.CreateIndex(
            name: "IX_StudentDisciplineEvents_StudentDisciplineId_OccurredAt",
            table: "StudentDisciplineEvents",
            columns: new[] { "StudentDisciplineId", "OccurredAt" });

        migrationBuilder.CreateIndex(
            name: "IX_StudentDisciplines_StudentId_State",
            table: "StudentDisciplines",
            columns: new[] { "StudentId", "State" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "StudentDisciplineEvents");

        migrationBuilder.DropTable(
            name: "StudentDisciplines");
    }
}
