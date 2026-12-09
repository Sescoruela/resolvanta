using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Resolvanta.Web.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddAiEvaluation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CurrentAttemptId",
                schema: "resolvanta",
                table: "IncidentAiProposals",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "ReviewNeedsCorrection",
                schema: "resolvanta",
                table: "IncidentAiProposals",
                type: "boolean",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "AiProposalAttempts",
                schema: "resolvanta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Provider = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    Model = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    StartedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    Outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    Decision = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    LatencyMs = table.Column<long>(type: "bigint", nullable: true),
                    InputTokens = table.Column<int>(type: "integer", nullable: true),
                    OutputTokens = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AiProposalAttempts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AiProposalAttempts_Incidents_IncidentId",
                        column: x => x.IncidentId,
                        principalSchema: "resolvanta",
                        principalTable: "Incidents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IncidentAiProposals_CurrentAttemptId",
                schema: "resolvanta",
                table: "IncidentAiProposals",
                column: "CurrentAttemptId");

            migrationBuilder.CreateIndex(
                name: "IX_AiProposalAttempts_IncidentId",
                schema: "resolvanta",
                table: "AiProposalAttempts",
                column: "IncidentId");

            migrationBuilder.CreateIndex(
                name: "IX_AiProposalAttempts_StartedAt",
                schema: "resolvanta",
                table: "AiProposalAttempts",
                column: "StartedAt");

            migrationBuilder.AddForeignKey(
                name: "FK_IncidentAiProposals_AiProposalAttempts_CurrentAttemptId",
                schema: "resolvanta",
                table: "IncidentAiProposals",
                column: "CurrentAttemptId",
                principalSchema: "resolvanta",
                principalTable: "AiProposalAttempts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_IncidentAiProposals_AiProposalAttempts_CurrentAttemptId",
                schema: "resolvanta",
                table: "IncidentAiProposals");

            migrationBuilder.DropTable(
                name: "AiProposalAttempts",
                schema: "resolvanta");

            migrationBuilder.DropIndex(
                name: "IX_IncidentAiProposals_CurrentAttemptId",
                schema: "resolvanta",
                table: "IncidentAiProposals");

            migrationBuilder.DropColumn(
                name: "CurrentAttemptId",
                schema: "resolvanta",
                table: "IncidentAiProposals");

            migrationBuilder.DropColumn(
                name: "ReviewNeedsCorrection",
                schema: "resolvanta",
                table: "IncidentAiProposals");
        }
    }
}
