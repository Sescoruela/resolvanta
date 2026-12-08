using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Resolvanta.Web.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIncidentLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AssigneeId",
                schema: "resolvanta",
                table: "Incidents",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CalculatedPriority",
                schema: "resolvanta",
                table: "Incidents",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ClosedAt",
                schema: "resolvanta",
                table: "Incidents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Impact",
                schema: "resolvanta",
                table: "Incidents",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PendingInformation",
                schema: "resolvanta",
                table: "Incidents",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Priority",
                schema: "resolvanta",
                table: "Incidents",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ResolvedAt",
                schema: "resolvanta",
                table: "Incidents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Solution",
                schema: "resolvanta",
                table: "Incidents",
                type: "character varying(4000)",
                maxLength: 4000,
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "UpdatedAt",
                schema: "resolvanta",
                table: "Incidents",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Urgency",
                schema: "resolvanta",
                table: "Incidents",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "resolvanta",
                table: "Incidents",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateTable(
                name: "IncidentEvents",
                schema: "resolvanta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ActorId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    PreviousValues = table.Column<string>(type: "jsonb", nullable: false),
                    NewValues = table.Column<string>(type: "jsonb", nullable: false),
                    IsPublic = table.Column<bool>(type: "boolean", nullable: false),
                    PublicNote = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    InternalNote = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncidentEvents", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IncidentEvents_AspNetUsers_ActorId",
                        column: x => x.ActorId,
                        principalSchema: "resolvanta",
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IncidentEvents_Incidents_IncidentId",
                        column: x => x.IncidentId,
                        principalSchema: "resolvanta",
                        principalTable: "Incidents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Incidents_AssigneeId",
                schema: "resolvanta",
                table: "Incidents",
                column: "AssigneeId");

            migrationBuilder.CreateIndex(
                name: "IX_IncidentEvents_ActorId",
                schema: "resolvanta",
                table: "IncidentEvents",
                column: "ActorId");

            migrationBuilder.CreateIndex(
                name: "IX_IncidentEvents_IncidentId_CreatedAt",
                schema: "resolvanta",
                table: "IncidentEvents",
                columns: new[] { "IncidentId", "CreatedAt" });

            migrationBuilder.AddForeignKey(
                name: "FK_Incidents_AspNetUsers_AssigneeId",
                schema: "resolvanta",
                table: "Incidents",
                column: "AssigneeId",
                principalSchema: "resolvanta",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Incidents_AspNetUsers_AssigneeId",
                schema: "resolvanta",
                table: "Incidents");

            migrationBuilder.DropTable(
                name: "IncidentEvents",
                schema: "resolvanta");

            migrationBuilder.DropIndex(
                name: "IX_Incidents_AssigneeId",
                schema: "resolvanta",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "AssigneeId",
                schema: "resolvanta",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "CalculatedPriority",
                schema: "resolvanta",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "ClosedAt",
                schema: "resolvanta",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "Impact",
                schema: "resolvanta",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "PendingInformation",
                schema: "resolvanta",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "Priority",
                schema: "resolvanta",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "ResolvedAt",
                schema: "resolvanta",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "Solution",
                schema: "resolvanta",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "UpdatedAt",
                schema: "resolvanta",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "Urgency",
                schema: "resolvanta",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "resolvanta",
                table: "Incidents");
        }
    }
}
