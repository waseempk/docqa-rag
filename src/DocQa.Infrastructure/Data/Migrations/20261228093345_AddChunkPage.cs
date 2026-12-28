using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DocQa.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddChunkPage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Page",
                table: "chat_chunks",
                type: "integer",
                nullable: true);
        
            // PDFs uploaded before this change have no page numbers. Embed them again; the files are stored.
            migrationBuilder.Sql("""
                DELETE FROM chat_chunks WHERE "DocumentId" IN (SELECT "Id" FROM chat_documents WHERE lower("FileName") LIKE '%.pdf');
                UPDATE chat_documents SET "Status" = 0, "ChunkCount" = 0 WHERE lower("FileName") LIKE '%.pdf' AND "Status" = 1;
                """);
}

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Page",
                table: "chat_chunks");
        }
    }
}
