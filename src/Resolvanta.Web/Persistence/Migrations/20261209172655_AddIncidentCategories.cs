using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Resolvanta.Web.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddIncidentCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "CategoryId",
                schema: "resolvanta",
                table: "Incidents",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "IncidentCategories",
                schema: "resolvanta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    NormalizedName = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncidentCategories", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Incidents_CategoryId",
                schema: "resolvanta",
                table: "Incidents",
                column: "CategoryId");

            migrationBuilder.CreateIndex(
                name: "IX_IncidentCategories_NormalizedName",
                schema: "resolvanta",
                table: "IncidentCategories",
                column: "NormalizedName",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Incidents_IncidentCategories_CategoryId",
                schema: "resolvanta",
                table: "Incidents",
                column: "CategoryId",
                principalSchema: "resolvanta",
                principalTable: "IncidentCategories",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Incidents_IncidentCategories_CategoryId",
                schema: "resolvanta",
                table: "Incidents");

            migrationBuilder.DropTable(
                name: "IncidentCategories",
                schema: "resolvanta");

            migrationBuilder.DropIndex(
                name: "IX_Incidents_CategoryId",
                schema: "resolvanta",
                table: "Incidents");

            migrationBuilder.DropColumn(
                name: "CategoryId",
                schema: "resolvanta",
                table: "Incidents");
        }
    }
}
