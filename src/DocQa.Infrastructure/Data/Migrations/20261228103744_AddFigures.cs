using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DocQa.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddFigures : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "FigureId",
                table: "chat_chunks",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "chat_figures",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ChatId = table.Column<Guid>(type: "uuid", nullable: false),
                    DocumentId = table.Column<Guid>(type: "uuid", nullable: false),
                    MediaType = table.Column<string>(type: "text", nullable: false),
                    Content = table.Column<byte[]>(type: "bytea", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_chat_figures", x => x.Id);
                    table.ForeignKey(
                        name: "FK_chat_figures_chat_documents_DocumentId",
                        column: x => x.DocumentId,
                        principalTable: "chat_documents",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_chat_figures_DocumentId",
                table: "chat_figures",
                column: "DocumentId");

            // Files uploaded before this change have no figures yet. The originals are stored, so read them again.
            migrationBuilder.Sql("""
                DELETE FROM chat_chunks WHERE "DocumentId" IN (SELECT "Id" FROM chat_documents WHERE lower("FileName") LIKE '%.pdf' OR lower("FileName") LIKE '%.docx');
                UPDATE chat_documents SET "Status" = 0, "ChunkCount" = 0, "Attempts" = 0, "LockedUntil" = NULL
                WHERE "Status" = 1 AND (lower("FileName") LIKE '%.pdf' OR lower("FileName") LIKE '%.docx');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "chat_figures");

            migrationBuilder.DropColumn(
                name: "FigureId",
                table: "chat_chunks");
        }
    }
}
