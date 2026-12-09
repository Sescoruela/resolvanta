using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Resolvanta.Web.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddKnowledgeArticles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Articles",
                schema: "resolvanta",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Audience = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    ClientCompanyId = table.Column<Guid>(type: "uuid", nullable: true),
                    DraftTitle = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    DraftBody = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    DraftPending = table.Column<bool>(type: "boolean", nullable: false),
                    PublishedNumber = table.Column<int>(type: "integer", nullable: true),
                    ArchivedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Articles", x => x.Id);
                    table.CheckConstraint("CK_Articles_AudienceCompany", "(\"Audience\" = 'Client') = (\"ClientCompanyId\" IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_Articles_ClientCompanies_ClientCompanyId",
                        column: x => x.ClientCompanyId,
                        principalSchema: "resolvanta",
                        principalTable: "ClientCompanies",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ArticleRevisions",
                schema: "resolvanta",
                columns: table => new
                {
                    ArticleId = table.Column<Guid>(type: "uuid", nullable: false),
                    Number = table.Column<int>(type: "integer", nullable: false),
                    Title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Body = table.Column<string>(type: "character varying(20000)", maxLength: 20000, nullable: false),
                    AuthorId = table.Column<Guid>(type: "uuid", nullable: false),
                    PublishedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ArticleRevisions", x => new { x.ArticleId, x.Number });
                    table.ForeignKey(
                        name: "FK_ArticleRevisions_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalSchema: "resolvanta",
                        principalTable: "Articles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ArticleRevisions_AspNetUsers_AuthorId",
                        column: x => x.AuthorId,
                        principalSchema: "resolvanta",
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "IncidentArticleLinks",
                schema: "resolvanta",
                columns: table => new
                {
                    IncidentId = table.Column<Guid>(type: "uuid", nullable: false),
                    ArticleId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IncidentArticleLinks", x => new { x.IncidentId, x.ArticleId });
                    table.ForeignKey(
                        name: "FK_IncidentArticleLinks_Articles_ArticleId",
                        column: x => x.ArticleId,
                        principalSchema: "resolvanta",
                        principalTable: "Articles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_IncidentArticleLinks_Incidents_IncidentId",
                        column: x => x.IncidentId,
                        principalSchema: "resolvanta",
                        principalTable: "Incidents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ArticleRevisions_AuthorId",
                schema: "resolvanta",
                table: "ArticleRevisions",
                column: "AuthorId");

            migrationBuilder.CreateIndex(
                name: "IX_Articles_ClientCompanyId",
                schema: "resolvanta",
                table: "Articles",
                column: "ClientCompanyId");

            migrationBuilder.CreateIndex(
                name: "IX_IncidentArticleLinks_ArticleId",
                schema: "resolvanta",
                table: "IncidentArticleLinks",
                column: "ArticleId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ArticleRevisions",
                schema: "resolvanta");

            migrationBuilder.DropTable(
                name: "IncidentArticleLinks",
                schema: "resolvanta");

            migrationBuilder.DropTable(
                name: "Articles",
                schema: "resolvanta");
        }
    }
}
