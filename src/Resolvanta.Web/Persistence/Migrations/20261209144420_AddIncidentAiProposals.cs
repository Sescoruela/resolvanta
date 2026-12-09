using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Resolvanta.Web.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIncidentAiProposals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsAutomated",
                schema: "resolvanta",
                table: "IncidentComments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "SourceData",
                schema: "resolvanta",
                table: "IncidentComments",
                type: "jsonb",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DraftAutoReply",
                schema: "resolvanta",
                table: "Articles",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AutoReply",
                schema: "resolvanta",
                table: "ArticleRevisions",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "IncidentAiProposals",
                schema: "resolvanta",
                columns: table => new
                {
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Automatic = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    ClaimId = table.Column<Guid>(type: "uuid", nullable: true),
                    IncidentVersion = table.Column<long>(type: "bigint", nullable: true),
                    Impact = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Urgency = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: true),
                    Summary = table.Column<string>(type: "character varying(600)", maxLength: 600, nullable: true),
                    Draft = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    Sources = table.Column<string>(type: "jsonb", nullable: true),
                    ReplyCommentId = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedById = table.Column<Guid>(type: "uuid", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    LatencyMs = table.Column<long>(type: "bigint", nullable: true),
                    InputTokens = table.Column<int>(type: "integer", nullable: true),
                    OutputTokens = table.Column<int>(type: "integer", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncidentAiProposals", x => x.IncidentId);
                    table.ForeignKey(
                        name: "FK_IncidentAiProposals_AspNetUsers_ReviewedById",
                        column: x => x.ReviewedById,
                        principalSchema: "resolvanta",
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IncidentAiProposals_IncidentComments_ReplyCommentId",
                        column: x => x.ReplyCommentId,
                        principalSchema: "resolvanta",
                        principalTable: "IncidentComments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IncidentAiProposals_Incidents_IncidentId",
                        column: x => x.IncidentId,
                        principalSchema: "resolvanta",
                        principalTable: "Incidents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.Sql("""
                INSERT INTO resolvanta."AspNetUsers"
                    ("Id", "Name", "Email", "NormalizedEmail", "Status", "SecurityStamp", "ConcurrencyStamp",
                     "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
                VALUES ('4a0426fc-f19c-4c94-8a2c-f7a6eb55e0c3', 'Asistente de Resolvanta',
                    'resolvanta-ia-4a0426fc@system.invalid', 'RESOLVANTA-IA-4A0426FC@SYSTEM.INVALID', 'Disabled',
                    'resolvanta-noninteractive-assistant', 'resolvanta-noninteractive-assistant', false, false, false, false, 0)
                ON CONFLICT ("Id") DO NOTHING;

                UPDATE resolvanta."IncidentComments" SET "IsAutomated" = true
                WHERE "AuthorId" = '4a0426fc-f19c-4c94-8a2c-f7a6eb55e0c3';
                """);

            migrationBuilder.CreateIndex(
                name: "IX_IncidentAiProposals_ReplyCommentId",
                schema: "resolvanta",
                table: "IncidentAiProposals",
                column: "ReplyCommentId");

            migrationBuilder.CreateIndex(
                name: "IX_IncidentAiProposals_ReviewedById",
                schema: "resolvanta",
                table: "IncidentAiProposals",
                column: "ReviewedById");

            migrationBuilder.CreateIndex(
                name: "IX_IncidentAiProposals_Status_UpdatedAt",
                schema: "resolvanta",
                table: "IncidentAiProposals",
                columns: new[] { "Status", "UpdatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IncidentAiProposals",
                schema: "resolvanta");

            migrationBuilder.Sql("""
                DELETE FROM resolvanta."AspNetUsers" AS assistant
                WHERE assistant."Id" = '4a0426fc-f19c-4c94-8a2c-f7a6eb55e0c3'
                    AND NOT EXISTS (
                        SELECT 1 FROM resolvanta."IncidentComments" AS comment WHERE comment."AuthorId" = assistant."Id")
                    AND NOT EXISTS (
                        SELECT 1 FROM resolvanta."IncidentEvents" AS event WHERE event."ActorId" = assistant."Id");
                """);

            migrationBuilder.DropColumn(
                name: "IsAutomated",
                schema: "resolvanta",
                table: "IncidentComments");

            migrationBuilder.DropColumn(
                name: "SourceData",
                schema: "resolvanta",
                table: "IncidentComments");

            migrationBuilder.DropColumn(
                name: "DraftAutoReply",
                schema: "resolvanta",
                table: "Articles");

            migrationBuilder.DropColumn(
                name: "AutoReply",
                schema: "resolvanta",
                table: "ArticleRevisions");
        }
    }
}
