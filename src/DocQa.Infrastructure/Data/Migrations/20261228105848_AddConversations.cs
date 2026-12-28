using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DocQa.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddConversations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_chat_messages_AspNetUsers_UserId",
                table: "chat_messages");

            migrationBuilder.DropForeignKey(
                name: "FK_chat_messages_chats_ChatId",
                table: "chat_messages");

            migrationBuilder.DropIndex(
                name: "IX_chat_messages_ChatId_UserId_Id",
                table: "chat_messages");

            migrationBuilder.DropIndex(
                name: "IX_chat_messages_UserId",
                table: "chat_messages");

            migrationBuilder.RenameColumn(
                name: "ChatId",
                table: "chat_messages",
                newName: "ConversationId");

            migrationBuilder.CreateTable(
                name: "chat_conversations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ChatId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<string>(type: "text", nullable: false),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_chat_conversations", x => x.Id);
                    table.ForeignKey(
                        name: "FK_chat_conversations_AspNetUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AspNetUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_chat_conversations_chats_ChatId",
                        column: x => x.ChatId,
                        principalTable: "chats",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            // Everything a person asked in a chat becomes one conversation, named after the first question.
            // ConversationId still holds the chat's id here, because the column was only renamed.
            migrationBuilder.Sql("""
                INSERT INTO chat_conversations ("Id", "ChatId", "UserId", "Name", "UpdatedAt")
                SELECT gen_random_uuid(), "ConversationId", "UserId",
                       coalesce(left(regexp_replace((array_agg("Text" ORDER BY "Id") FILTER (WHERE "FromUser"))[1], '\s+', ' ', 'g'), 60), 'Earlier questions'),
                       max("CreatedAt")
                FROM chat_messages GROUP BY "ConversationId", "UserId";
                UPDATE chat_messages m SET "ConversationId" = c."Id" FROM chat_conversations c
                WHERE c."ChatId" = m."ConversationId" AND c."UserId" = m."UserId";
                """);

            migrationBuilder.DropColumn(
                name: "UserId",
                table: "chat_messages");

            migrationBuilder.CreateIndex(
                name: "IX_chat_messages_ConversationId_Id",
                table: "chat_messages",
                columns: new[] { "ConversationId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_chat_conversations_ChatId_UserId_UpdatedAt",
                table: "chat_conversations",
                columns: new[] { "ChatId", "UserId", "UpdatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_chat_conversations_UserId",
                table: "chat_conversations",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_chat_messages_chat_conversations_ConversationId",
                table: "chat_messages",
                column: "ConversationId",
                principalTable: "chat_conversations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_chat_messages_chat_conversations_ConversationId",
                table: "chat_messages");

            migrationBuilder.DropIndex(
                name: "IX_chat_messages_ConversationId_Id",
                table: "chat_messages");

            migrationBuilder.RenameColumn(
                name: "ConversationId",
                table: "chat_messages",
                newName: "ChatId");

            migrationBuilder.AddColumn<string>(
                name: "UserId",
                table: "chat_messages",
                type: "text",
                nullable: false,
                defaultValue: "");

            migrationBuilder.Sql("""
                UPDATE chat_messages m SET "ChatId" = c."ChatId", "UserId" = c."UserId" FROM chat_conversations c WHERE c."Id" = m."ChatId";
                """);

            migrationBuilder.DropTable(
                name: "chat_conversations");

            migrationBuilder.CreateIndex(
                name: "IX_chat_messages_ChatId_UserId_Id",
                table: "chat_messages",
                columns: new[] { "ChatId", "UserId", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_chat_messages_UserId",
                table: "chat_messages",
                column: "UserId");

            migrationBuilder.AddForeignKey(
                name: "FK_chat_messages_AspNetUsers_UserId",
                table: "chat_messages",
                column: "UserId",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_chat_messages_chats_ChatId",
                table: "chat_messages",
                column: "ChatId",
                principalTable: "chats",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
