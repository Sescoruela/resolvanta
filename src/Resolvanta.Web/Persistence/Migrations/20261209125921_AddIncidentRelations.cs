using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Resolvanta.Web.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIncidentRelations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IncidentRelations",
                schema: "resolvanta",
                columns: table => new
                {
                    FirstIncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    SecondIncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncidentRelations", x => new { x.FirstIncidentId, x.SecondIncidentId });
                    table.CheckConstraint("CK_IncidentRelations_OrderedPair", "\"FirstIncidentId\" < \"SecondIncidentId\"");
                    table.ForeignKey(
                        name: "FK_IncidentRelations_Incidents_FirstIncidentId",
                        column: x => x.FirstIncidentId,
                        principalSchema: "resolvanta",
                        principalTable: "Incidents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IncidentRelations_Incidents_SecondIncidentId",
                        column: x => x.SecondIncidentId,
                        principalSchema: "resolvanta",
                        principalTable: "Incidents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IncidentRelations_SecondIncidentId",
                schema: "resolvanta",
                table: "IncidentRelations",
                column: "SecondIncidentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IncidentRelations",
                schema: "resolvanta");
        }
    }
}
