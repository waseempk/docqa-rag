using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;

namespace DocQa.IntegrationTests;

public class ConversationTests(AppFixture app) : IClassFixture<AppFixture>
{
    private static async Task<JsonElement> AskAsync(HttpClient client, string chat, string question, string? conversationId = null)
    {
        var response = await client.PostAsJsonAsync($"/api/chats/{chat}/ask", new { question, conversationId });
        response.EnsureSuccessStatusCode();
        var last = (await response.Content.ReadAsStringAsync()).Trim().Split('\n')[^1];
        return JsonDocument.Parse(last).RootElement.GetProperty("conversation");
    }

    private static async Task<string[]> NamesAsync(HttpClient client, string chat) =>
        (await AppFixture.JsonAsync(client, $"/api/chats/{chat}/conversations")).EnumerateArray().Select(c => c.GetProperty("name").GetString()!).ToArray();

    [Fact]
    public async Task A_first_question_names_a_new_conversation_and_others_continue_it()
    {
        var chat = await app.CreateChatAsync("talk.txt", "Talk text");

        var first = await AskAsync(app.Owner, chat, "Holiday rules?");   // the fake model gives the question back as the name
        var id = first.GetProperty("id").GetString()!;
        await AskAsync(app.Owner, chat, "Sick leave?");
        await AskAsync(app.Owner, chat, "And in Leeds?", id);

        Assert.Equal(["Holiday rules?", "Sick leave?"], await NamesAsync(app.Owner, chat));   // last used first
        Assert.Equal(4, (await AppFixture.JsonAsync(app.Owner, $"/api/chats/{chat}/conversations/{id}/messages")).GetArrayLength());

        var url = $"/api/chats/{chat}/conversations/{id}";
        Assert.Equal(HttpStatusCode.NoContent, (await app.Owner.PutAsJsonAsync(url, new { name = "Time off" })).StatusCode);
        Assert.Equal(["Time off", "Sick leave?"], await NamesAsync(app.Owner, chat));

        Assert.Equal(HttpStatusCode.NoContent, (await app.Owner.DeleteAsync(url)).StatusCode);
        Assert.Equal(["Sick leave?"], await NamesAsync(app.Owner, chat));
    }

    [Fact]
    public async Task Nobody_can_use_the_conversation_of_someone_else_or_of_another_chat()
    {
        var owner = await app.CreateUserAsync("talker@test.local", canCreateChats: true);
        var chat = await app.CreateChatAsync("private.txt", "Private text");
        var other = await app.CreateChatAsync("elsewhere.txt", "Elsewhere text");
        foreach (var c in new[] { chat, other })
            (await app.Owner.PostAsJsonAsync($"/api/chats/{c}/members", new { email = "talker@test.local" })).EnsureSuccessStatusCode();
        var id = (await AskAsync(owner, chat, "My secret question")).GetProperty("id").GetString()!;

        // The owner of the chat, and then the right person through the wrong chat.
        foreach (var (client, through) in new[] { (app.Owner, chat), (owner, other) })
        {
            var url = $"/api/chats/{through}/conversations/{id}";
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url + "/messages")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(url, new { name = "x" })).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(url)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound,
                (await client.PostAsJsonAsync($"/api/chats/{through}/ask", new { question = "x", conversationId = id })).StatusCode);
        }
        Assert.Equal(["My secret question"], await NamesAsync(owner, chat));
    }

    [Fact]
    public async Task Upgrading_keeps_old_messages_as_one_conversation_per_person()
    {
        await using (var server = new NpgsqlConnection(app.AdminConnection))
        {
            await server.OpenAsync();
            await new NpgsqlCommand("CREATE DATABASE upgrade_test", server).ExecuteNonQueryAsync();
        }
        var connection = new NpgsqlConnectionStringBuilder(app.AdminConnection) { Database = "upgrade_test" }.ConnectionString;
        await using var db = new DocQaDbContext(new DbContextOptionsBuilder<DocQaDbContext>().UseNpgsql(connection, n => n.UseVector()).Options);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("AddFigures");
        await db.Database.ExecuteSqlRawAsync("""
            INSERT INTO "AspNetUsers" ("Id","DisplayName","IsActive","IsAdmin","CanCreateChats","MustChangePassword","EmailConfirmed","PhoneNumberConfirmed","TwoFactorEnabled","LockoutEnabled","AccessFailedCount")
            SELECT u, u, true, false, false, false, false, false, false, false, 0 FROM unnest(ARRAY['a','b']) u;
            INSERT INTO chats ("Id","Name","OwnerId","CreatedAt") VALUES ('00000000-0000-0000-0000-000000000001','HR','a',now());
            INSERT INTO chat_messages ("ChatId","UserId","FromUser","Text","CreatedAt")
            SELECT '00000000-0000-0000-0000-000000000001', u, n % 2 = 1, u || n, now() FROM unnest(ARRAY['a','b']) u, generate_series(1,4) n;
            """);

        await migrator.MigrateAsync();

        Assert.Equal(["a1", "b1"], await db.Conversations.OrderBy(c => c.UserId).Select(c => c.Name).ToListAsync());
        foreach (var c in await db.Conversations.ToListAsync())
            Assert.Equal(Enumerable.Range(1, 4).Select(n => c.UserId + n),
                await db.ChatMessages.Where(m => m.ConversationId == c.Id).OrderBy(m => m.Id).Select(m => m.Text).ToListAsync());
    }
}
