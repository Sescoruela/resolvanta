using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Resolvanta.Web.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIncidentConversation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_IncidentEvents_IncidentId_CreatedAt",
                schema: "resolvanta",
                table: "IncidentEvents");

            migrationBuilder.AddColumn<Guid>(
                name: "CommentId",
                schema: "resolvanta",
                table: "IncidentEvents",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "IncidentComments",
                schema: "resolvanta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    AuthorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Body = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    IsInternal = table.Column<bool>(type: "boolean", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    EditedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncidentComments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IncidentComments_AspNetUsers_AuthorId",
                        column: x => x.AuthorId,
                        principalSchema: "resolvanta",
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IncidentComments_Incidents_IncidentId",
                        column: x => x.IncidentId,
                        principalSchema: "resolvanta",
                        principalTable: "Incidents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IncidentEvents_CommentId",
                schema: "resolvanta",
                table: "IncidentEvents",
                column: "CommentId");

            migrationBuilder.CreateIndex(
                name: "IX_IncidentEvents_IncidentId_CreatedAt_Id",
                schema: "resolvanta",
                table: "IncidentEvents",
                columns: new[] { "IncidentId", "CreatedAt", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_IncidentComments_AuthorId",
                schema: "resolvanta",
                table: "IncidentComments",
                column: "AuthorId");

            migrationBuilder.CreateIndex(
                name: "IX_IncidentComments_IncidentId_CreatedAt_Id",
                schema: "resolvanta",
                table: "IncidentComments",
                columns: new[] { "IncidentId", "CreatedAt", "Id" });

            migrationBuilder.AddForeignKey(
                name: "FK_IncidentEvents_IncidentComments_CommentId",
                schema: "resolvanta",
                table: "IncidentEvents",
                column: "CommentId",
                principalSchema: "resolvanta",
                principalTable: "IncidentComments",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_IncidentEvents_IncidentComments_CommentId",
                schema: "resolvanta",
                table: "IncidentEvents");

            migrationBuilder.DropTable(
                name: "IncidentComments",
                schema: "resolvanta");

            migrationBuilder.DropIndex(
                name: "IX_IncidentEvents_CommentId",
                schema: "resolvanta",
                table: "IncidentEvents");

            migrationBuilder.DropIndex(
                name: "IX_IncidentEvents_IncidentId_CreatedAt_Id",
                schema: "resolvanta",
                table: "IncidentEvents");

            migrationBuilder.DropColumn(
                name: "CommentId",
                schema: "resolvanta",
                table: "IncidentEvents");

            migrationBuilder.CreateIndex(
                name: "IX_IncidentEvents_IncidentId_CreatedAt",
                schema: "resolvanta",
                table: "IncidentEvents",
                columns: new[] { "IncidentId", "CreatedAt" });
        }
    }
}
