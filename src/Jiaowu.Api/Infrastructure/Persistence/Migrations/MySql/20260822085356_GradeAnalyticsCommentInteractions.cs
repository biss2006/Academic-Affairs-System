using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jiaowu.Api.Infrastructure.Persistence.Migrations.MySql
{
    /// <inheritdoc />
    public partial class GradeAnalyticsCommentInteractions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "GradeAnalyticsComments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    CourseId = table.Column<Guid>(type: "char(36)", nullable: false),
                    ParentCommentId = table.Column<Guid>(type: "char(36)", nullable: true),
                    AuthorUserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    IsAnonymous = table.Column<bool>(type: "tinyint(1)", nullable: false),
                    Content = table.Column<string>(type: "varchar(1000)", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GradeAnalyticsComments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GradeAnalyticsComments_AspNetUsers_AuthorUserId",
                        column: x => x.AuthorUserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GradeAnalyticsComments_Courses_CourseId",
                        column: x => x.CourseId,
                        principalTable: "Courses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GradeAnalyticsComments_GradeAnalyticsComments_ParentCommentId",
                        column: x => x.ParentCommentId,
                        principalTable: "GradeAnalyticsComments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateTable(
                name: "GradeAnalyticsCommentReactions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "char(36)", nullable: false),
                    CommentId = table.Column<Guid>(type: "char(36)", nullable: false),
                    UserId = table.Column<Guid>(type: "char(36)", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime(6)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_GradeAnalyticsCommentReactions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_GradeAnalyticsCommentReactions_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_GradeAnalyticsCommentReactions_GradeAnalyticsComments_Commen~",
                        column: x => x.CommentId,
                        principalTable: "GradeAnalyticsComments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                })
                .Annotation("MySQL:Charset", "utf8mb4");

            migrationBuilder.CreateIndex(
                name: "IX_GradeAnalyticsCommentReactions_CommentId_UserId_Type",
                table: "GradeAnalyticsCommentReactions",
                columns: new[] { "CommentId", "UserId", "Type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_GradeAnalyticsCommentReactions_UserId",
                table: "GradeAnalyticsCommentReactions",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_GradeAnalyticsComments_AuthorUserId",
                table: "GradeAnalyticsComments",
                column: "AuthorUserId");

            migrationBuilder.CreateIndex(
                name: "IX_GradeAnalyticsComments_CourseId_CreatedAt_Id",
                table: "GradeAnalyticsComments",
                columns: new[] { "CourseId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_GradeAnalyticsComments_ParentCommentId_CreatedAt_Id",
                table: "GradeAnalyticsComments",
                columns: new[] { "ParentCommentId", "CreatedAt", "Id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "GradeAnalyticsCommentReactions");

            migrationBuilder.DropTable(
                name: "GradeAnalyticsComments");
        }
    }
}
