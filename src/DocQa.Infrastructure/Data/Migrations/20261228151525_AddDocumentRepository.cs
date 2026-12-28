using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using Pgvector;

#nullable disable

namespace DocQa.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddDocumentRepository : Migration
    {
        // Written by hand: the generated version dropped the tables, and every uploaded document with them.
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE chat_documents RENAME TO library_documents;
                ALTER TABLE chat_chunks RENAME TO library_chunks;
                ALTER TABLE chat_figures RENAME TO library_figures;

                ALTER TABLE library_documents RENAME CONSTRAINT "PK_chat_documents" TO "PK_library_documents";
                ALTER TABLE library_chunks RENAME CONSTRAINT "PK_chat_chunks" TO "PK_library_chunks";
                ALTER TABLE library_figures RENAME CONSTRAINT "PK_chat_figures" TO "PK_library_figures";
                ALTER TABLE library_chunks RENAME CONSTRAINT "FK_chat_chunks_chat_documents_DocumentId" TO "FK_library_chunks_library_documents_DocumentId";
                ALTER TABLE library_figures RENAME CONSTRAINT "FK_chat_figures_chat_documents_DocumentId" TO "FK_library_figures_library_documents_DocumentId";
                ALTER INDEX "IX_chat_documents_Status" RENAME TO "IX_library_documents_Status";
                ALTER INDEX "IX_chat_chunks_DocumentId" RENAME TO "IX_library_chunks_DocumentId";
                ALTER INDEX "IX_chat_figures_DocumentId" RENAME TO "IX_library_figures_DocumentId";

                -- Every document stays in the chat it was in.
                CREATE TABLE chat_documents (
                    "ChatId" uuid NOT NULL,
                    "DocumentId" uuid NOT NULL,
                    CONSTRAINT "PK_chat_documents" PRIMARY KEY ("ChatId", "DocumentId"),
                    CONSTRAINT "FK_chat_documents_chats_ChatId" FOREIGN KEY ("ChatId") REFERENCES chats ("Id") ON DELETE CASCADE,
                    CONSTRAINT "FK_chat_documents_library_documents_DocumentId" FOREIGN KEY ("DocumentId") REFERENCES library_documents ("Id") ON DELETE CASCADE);
                CREATE INDEX "IX_chat_documents_DocumentId" ON chat_documents ("DocumentId");
                INSERT INTO chat_documents ("ChatId", "DocumentId") SELECT "ChatId", "Id" FROM library_documents;

                -- Only the owner of a chat could upload to it.
                ALTER TABLE library_documents ADD "UploadedById" text;
                UPDATE library_documents d SET "UploadedById" = c."OwnerId" FROM chats c WHERE c."Id" = d."ChatId";
                ALTER TABLE library_documents ALTER "UploadedById" SET NOT NULL;
                ALTER TABLE library_documents ADD CONSTRAINT "FK_library_documents_AspNetUsers_UploadedById"
                    FOREIGN KEY ("UploadedById") REFERENCES "AspNetUsers" ("Id") ON DELETE RESTRICT;
                CREATE INDEX "IX_library_documents_UploadedById" ON library_documents ("UploadedById");

                -- Dropping a column drops its indexes and foreign key too.
                ALTER TABLE library_documents DROP "ChatId";
                ALTER TABLE library_chunks DROP "ChatId";
                ALTER TABLE library_figures DROP "ChatId";

                -- Two chats could each have a "report.pdf". The oldest keeps its name, the others become "report (1a2b3c4d).pdf".
                UPDATE library_documents d
                SET "FileName" = left(regexp_replace(d."FileName", '\.[^.]*$', ''), 180) || ' (' || left(d."Id"::text, 8) || ')' || substring(d."FileName" from '\.[^.]*$')
                FROM (SELECT "Id", row_number() OVER (PARTITION BY "FileName" ORDER BY "CreatedAt", "Id") AS n FROM library_documents) r
                WHERE r."Id" = d."Id" AND r.n > 1;
                CREATE UNIQUE INDEX "IX_library_documents_FileName" ON library_documents ("FileName");
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            // A document can now be in several chats or in none, which the old tables can't hold.
            throw new NotSupportedException("Restore a backup made before this migration instead.");
    }
}
