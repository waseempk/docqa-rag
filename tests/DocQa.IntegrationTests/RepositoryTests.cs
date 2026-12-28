using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Testcontainers.PostgreSql;

namespace DocQa.IntegrationTests;

public class RepositoryTests(AppFixture app) : IClassFixture<AppFixture>
{
    private static async Task<JsonElement?> FindAsync(HttpClient client, string fileName) =>
        (await AppFixture.JsonAsync(client, "/api/documents")).EnumerateArray()
            .Where(d => d.GetProperty("fileName").GetString() == fileName).Select(d => (JsonElement?)d).SingleOrDefault();

    private static async Task<string> NewChatAsync(HttpClient client) =>
        (await (await client.PostAsJsonAsync("/api/chats", new { name = "Another" })).Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("id").GetString()!;

    private static Task<HttpResponseMessage> AddAsync(HttpClient client, string chat, string? document) =>
        client.PostAsJsonAsync($"/api/chats/{chat}/documents/from-repository", new { documentIds = new[] { document } });

    private static async Task<string> AskAsync(HttpClient client, string chat) =>
        await (await client.PostAsJsonAsync($"/api/chats/{chat}/ask", new { question = "What?" })).Content.ReadAsStringAsync();

    private static MultipartFormDataContent File(string name) => new() { { new StringContent("Some text"), "file", name } };

    [Fact]
    public async Task An_upload_in_one_chat_can_be_used_in_another_persons_chat_until_it_is_removed_there()
    {
        var first = await app.CreateChatAsync("shared.txt", "Pears are yellow.");
        var colleague = await app.CreateUserAsync("colleague@test.local", canCreateChats: true);
        var second = await NewChatAsync(colleague);
        Assert.DoesNotContain("Pears", await AskAsync(colleague, second));   // in the repository, but not chosen for this chat

        var id = (await FindAsync(colleague, "shared.txt"))!.Value.GetProperty("id").GetString();
        for (var i = 0; i < 2; i++)   // choosing it twice does no harm
            (await AddAsync(colleague, second, id)).EnsureSuccessStatusCode();

        Assert.Contains("Pears are yellow.", await AskAsync(colleague, second));   // at once, nothing is embedded again
        Assert.Equal(2, (await FindAsync(colleague, "shared.txt"))!.Value.GetProperty("chatCount").GetInt32());

        (await colleague.DeleteAsync($"/api/chats/{second}/documents/{id}")).EnsureSuccessStatusCode();
        Assert.DoesNotContain("Pears", await AskAsync(colleague, second));
        Assert.Contains("Pears are yellow.", await AskAsync(app.Owner, first));
    }

    [Fact]
    public async Task Deleting_a_chat_keeps_its_documents_and_only_the_uploader_or_an_admin_deletes_those()
    {
        var chat = await app.CreateChatAsync("kept.txt", "Text");
        var other = await app.CreateUserAsync("not-the-uploader@test.local", canCreateChats: true);

        (await app.Owner.DeleteAsync($"/api/chats/{chat}")).EnsureSuccessStatusCode();

        var kept = (await FindAsync(other, "kept.txt"))!.Value;
        var url = $"/api/documents/{kept.GetProperty("id").GetString()}";
        Assert.Equal((0, false), (kept.GetProperty("chatCount").GetInt32(), kept.GetProperty("canDelete").GetBoolean()));
        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync(url)).StatusCode);
        (await app.Admin.DeleteAsync(url)).EnsureSuccessStatusCode();
        Assert.Null(await FindAsync(app.Owner, "kept.txt"));
    }

    [Fact]
    public async Task Whoever_may_delete_a_document_is_told_which_chats_use_it_and_it_disappears_from_all_of_them()
    {
        var chat = await app.CreateChatAsync("everywhere.txt", "Plums are purple.");   // the chat has the same name
        var other = await app.CreateUserAsync("second-chat@test.local", canCreateChats: true);
        var second = await NewChatAsync(other);
        var id = (await FindAsync(other, "everywhere.txt"))!.Value.GetProperty("id").GetString();
        (await AddAsync(other, second, id)).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync($"/api/documents/{id}/chats")).StatusCode);
        Assert.Equal(["Another", "everywhere.txt"], await app.Owner.GetFromJsonAsync<string[]>($"/api/documents/{id}/chats") ?? []);

        (await app.Owner.DeleteAsync($"/api/documents/{id}")).EnsureSuccessStatusCode();
        Assert.DoesNotContain("Plums", await AskAsync(app.Owner, chat));
        Assert.DoesNotContain("Plums", await AskAsync(other, second));
    }

    [Fact]
    public async Task People_who_can_only_ask_see_neither_the_repository_nor_the_other_people()
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Member.GetAsync("/api/documents")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Member.PostAsync("/api/documents", File("m.txt"))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Member.GetAsync("/api/people")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Anonymous().GetAsync("/api/documents")).StatusCode);
    }

    [Fact]
    public async Task Only_the_person_managing_a_chat_chooses_its_documents()
    {
        var chat = await app.CreateChatAsync("managed.txt", "Text");
        await AppFixture.AddMembersAsync(app.Owner, chat, "member@test.local");
        var stranger = await app.CreateUserAsync("stranger@test.local", canCreateChats: true);
        var id = (await FindAsync(stranger, "managed.txt"))!.Value.GetProperty("id").GetString();

        Assert.Equal(HttpStatusCode.Forbidden, (await AddAsync(app.Member, chat, id)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await AddAsync(stranger, chat, id)).StatusCode);
    }

    [Fact]
    public async Task A_file_name_is_used_once_even_when_uploaded_twice_at_the_same_moment()
    {
        var uploads = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => app.Owner.PostAsync("/api/documents", File("same.txt"))));

        Assert.Single(uploads, u => u.StatusCode == HttpStatusCode.Accepted);
        Assert.Equal(3, uploads.Count(u => u.StatusCode == HttpStatusCode.Conflict));
    }
}

/// <summary>Documents uploaded before the repository existed must survive the move.</summary>
public class RepositoryMigrationTests
{
    [Fact]
    public async Task Existing_documents_stay_in_their_chats_and_clashing_names_are_told_apart()
    {
        await using var server = new PostgreSqlBuilder("pgvector/pgvector:pg17").Build();
        await server.StartAsync();
        await using var db = new DocQaDbContext(new DbContextOptionsBuilder<DocQaDbContext>()
            .UseNpgsql(server.GetConnectionString(), n => n.UseVector()).Options);
        await db.GetService<IMigrator>().MigrateAsync("AddConversations");
        db.Users.Add(new AppUser { Id = "u", DisplayName = "U" });
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        db.Chats.AddRange(new ChatRow { Id = a, Name = "a", OwnerId = "u" }, new ChatRow { Id = b, Name = "b", OwnerId = "u" });
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO chat_documents ("Id", "ChatId", "FileName", "Size", "Content", "Status", "ChunkCount", "Attempts", "CreatedAt")
            VALUES (gen_random_uuid(), {a}, 'report.v1.pdf', 1, 'x', 1, 1, 1, now() - interval '1 day'),
                   (gen_random_uuid(), {b}, 'report.v1.pdf', 1, 'y', 1, 1, 1, now());
            INSERT INTO chat_chunks ("ChatId", "DocumentId", "Index", "Text", "Embedding")
            SELECT "ChatId", "Id", 0, 'text', array_fill(1, ARRAY[1536])::vector FROM chat_documents;
            INSERT INTO chat_figures ("Id", "ChatId", "DocumentId", "MediaType", "Content")
            SELECT gen_random_uuid(), "ChatId", "Id", 'image/png', 'z' FROM chat_documents;
            """);

        await db.Database.MigrateAsync();

        var links = await db.ChatDocuments.Join(db.LibraryDocuments, l => l.DocumentId, d => d.Id, (l, d) => new { l.ChatId, d.FileName, d.UploadedById })
            .ToDictionaryAsync(x => x.ChatId);
        Assert.Equal(("report.v1.pdf", "u"), (links[a].FileName, links[a].UploadedById));
        Assert.Matches(@"^report\.v1 \([0-9a-f]{8}\)\.pdf$", links[b].FileName);
        Assert.Equal((2, 2), (await db.LibraryChunks.CountAsync(), await db.LibraryFigures.CountAsync()));
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
