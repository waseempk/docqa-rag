using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DocQa.Application.Agent;
using DocQa.Infrastructure.Agent;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DocQa.IntegrationTests;

public class HardeningTests(AppFixture app) : IClassFixture<AppFixture>
{
    private static async Task<string> IdOf(HttpClient client) =>
        (await AppFixture.JsonAsync(client, "/api/auth/me")).GetProperty("id").GetString()!;

    private Task<HttpResponseMessage> SignIn(string email, string password) =>
        app.Anonymous().PostAsJsonAsync("/api/auth/login", new { email, password });

    private static Task<HttpResponseMessage> SetAccess(HttpClient admin, string id, bool canCreateChats, bool isActive) =>
        admin.PutAsJsonAsync($"/api/admin/users/{id}", new { displayName = "Changed", isAdmin = false, canCreateChats, isActive });

    // --- passwords

    [Fact]
    public async Task A_password_chosen_by_the_admin_must_be_changed_first()
    {
        (await app.Admin.PostAsJsonAsync("/api/admin/users", new
        {
            email = "new@test.local", displayName = "New", password = "chosen-by-the-admin", isAdmin = false, canCreateChats = true
        })).EnsureSuccessStatusCode();
        var client = await app.SignInAsync("new@test.local", "chosen-by-the-admin");

        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/chats")).StatusCode);

        (await client.PostAsJsonAsync("/api/auth/password",
            new { currentPassword = "chosen-by-the-admin", newPassword = "only-i-know-this" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/chats")).StatusCode);
    }

    [Fact]
    public async Task Changing_a_password_needs_the_current_one_and_ends_other_sessions()
    {
        var here = await app.CreateUserAsync("two-devices@test.local", canCreateChats: false);
        var elsewhere = await app.SignInAsync("two-devices@test.local");

        Assert.Equal(HttpStatusCode.BadRequest, (await here.PostAsJsonAsync("/api/auth/password",
            new { currentPassword = "not-the-password", newPassword = "a-brand-new-password" })).StatusCode);
        (await here.PostAsJsonAsync("/api/auth/password",
            new { currentPassword = AppFixture.Password, newPassword = "a-brand-new-password" })).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.OK, (await here.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await elsewhere.GetAsync("/api/auth/me")).StatusCode);
    }

    [Theory]
    [InlineData("guessed@test.local", true)]
    [InlineData("nobody@test.local", false)]
    public async Task Repeated_wrong_passwords_are_blocked_whether_or_not_the_account_exists(string email, bool exists)
    {
        if (exists)
            await app.CreateUserAsync(email, canCreateChats: false);

        for (var i = 0; i < 5; i++)
            Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(email, "wrong-password-here")).StatusCode);

        Assert.Equal(HttpStatusCode.TooManyRequests, (await SignIn(email, AppFixture.Password)).StatusCode);
    }

    // --- limits

    [Fact]
    public async Task Questions_per_day_are_limited_and_clearing_history_does_not_help()
    {
        var id = await app.CreateChatAsync("daily.txt", "Daily text");
        var user = await app.CreateUserAsync("curious@test.local", canCreateChats: false);
        (await app.Owner.PostAsJsonAsync($"/api/chats/{id}/members", new { email = "curious@test.local" })).EnsureSuccessStatusCode();

        // At the same moment, so a check that counts first and adds later would let too many through.
        var answers = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => user.PostAsJsonAsync($"/api/chats/{id}/ask", new { question = "What?" })));
        Assert.Equal(5, answers.Count(a => a.StatusCode == HttpStatusCode.OK));

        foreach (var c in (await AppFixture.JsonAsync(user, $"/api/chats/{id}/conversations")).EnumerateArray())
            (await user.DeleteAsync($"/api/chats/{id}/conversations/{c.GetProperty("id").GetString()}")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.TooManyRequests,
            (await user.PostAsJsonAsync($"/api/chats/{id}/ask", new { question = "What?" })).StatusCode);
    }

    [Fact]
    public async Task Storage_is_limited_per_owner_across_chats()
    {
        var user = await app.CreateUserAsync("hoarder@test.local", canCreateChats: true);
        async Task<HttpStatusCode> Upload()
        {
            var chat = await (await user.PostAsJsonAsync("/api/chats", new { name = "x" })).Content.ReadFromJsonAsync<JsonElement>();
            var form = new MultipartFormDataContent { { new ByteArrayContent(new byte[600 * 1024]), "file", "big.txt" } };
            return (await user.PostAsync($"/api/chats/{chat.GetProperty("id").GetString()}/documents", form)).StatusCode;
        }

        Assert.Equal(HttpStatusCode.Accepted, await Upload());     // 0.6 MB of the 1 MB used in these tests
        Assert.Equal(HttpStatusCode.BadRequest, await Upload());
    }

    // --- owners

    [Fact]
    public async Task Only_the_owner_renames_a_chat_and_hands_it_to_a_member_who_may_create_chats()
    {
        var id = await app.CreateChatAsync("handover.txt", "Text");
        var next = await app.CreateUserAsync("next@test.local", canCreateChats: true);
        foreach (var email in new[] { "next@test.local", "member@test.local" })
            (await app.Owner.PostAsJsonAsync($"/api/chats/{id}/members", new { email })).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Forbidden, (await app.Member.PutAsJsonAsync($"/api/chats/{id}", new { name = "Mine" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await next.PutAsJsonAsync($"/api/chats/{id}/owner", new { userId = await IdOf(next) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await app.Owner.PutAsJsonAsync($"/api/chats/{id}/owner", new { userId = await IdOf(app.Member) })).StatusCode);

        (await app.Owner.PutAsJsonAsync($"/api/chats/{id}", new { name = "Renamed" })).EnsureSuccessStatusCode();
        (await app.Owner.PutAsJsonAsync($"/api/chats/{id}/owner", new { userId = await IdOf(next) })).EnsureSuccessStatusCode();

        var chat = await AppFixture.JsonAsync(next, $"/api/chats/{id}");
        Assert.Equal("Renamed", chat.GetProperty("name").GetString());
        Assert.True(chat.GetProperty("canManage").GetBoolean());
        Assert.False((await AppFixture.JsonAsync(app.Owner, $"/api/chats/{id}")).GetProperty("canManage").GetBoolean());
    }

    [Fact]
    public async Task An_admin_can_rescue_a_stranded_chat_but_not_take_one_or_let_themselves_in()
    {
        var leaver = await app.CreateUserAsync("leaving-owner@test.local", canCreateChats: true);
        var chat = await (await leaver.PostAsJsonAsync("/api/chats", new { name = "Stranded" })).Content.ReadFromJsonAsync<JsonElement>();
        var url = $"/api/admin/stranded-chats/{chat.GetProperty("id").GetString()}/owner";
        (await leaver.PostAsJsonAsync($"/api/chats/{chat.GetProperty("id").GetString()}/members", new { email = "owner@test.local" })).EnsureSuccessStatusCode();
        var ownerId = await IdOf(app.Owner);

        Assert.Equal(HttpStatusCode.NotFound, (await app.Admin.PutAsJsonAsync(url, new { userId = ownerId })).StatusCode);

        (await SetAccess(app.Admin, await IdOf(leaver), canCreateChats: true, isActive: false)).EnsureSuccessStatusCode();
        Assert.Contains("Stranded", (await AppFixture.JsonAsync(app.Admin, "/api/admin/stranded-chats")).ToString());
        Assert.Equal(HttpStatusCode.BadRequest, (await app.Admin.PutAsJsonAsync(url, new { userId = await IdOf(app.Admin) })).StatusCode);

        (await app.Admin.PutAsJsonAsync(url, new { userId = ownerId })).EnsureSuccessStatusCode();
        Assert.Contains("gave the chat to owner@test.local", (await AppFixture.JsonAsync(app.Admin, "/api/admin/audit")).ToString());
    }

    // --- database account

    [Theory]
    [InlineData("CREATE TABLE sneaky (id int)")]
    [InlineData("DROP TABLE chats")]
    [InlineData("DELETE FROM audit_entries")]
    [InlineData("SELECT pg_read_file('/etc/passwd')")]
    [InlineData("COPY chats TO PROGRAM 'cat'")]
    public async Task The_app_account_cannot(string sql)
    {
        await using var connection = new NpgsqlConnection(app.AppConnection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);

        var error = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
    }

    // --- pages and API-key endpoints

    [Fact]
    public async Task Responses_carry_security_headers()
    {
        var response = await app.Anonymous().GetAsync("/api/auth/me");

        Assert.Contains("frame-ancestors 'none'", response.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.True(response.Headers.CacheControl!.NoStore);
    }

    [Fact]
    public async Task Debug_pages_are_missing_and_long_messages_refused_outside_development()
    {
        var client = app.Anonymous();
        client.DefaultRequestHeaders.Add("X-Api-Key", AppFixture.SupportKey);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/debug/chunks")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await client.PostAsJsonAsync("/stream", new { message = new string('x', 1001) })).StatusCode);
    }

    [Fact]
    public async Task A_ticket_draft_can_only_be_approved_once()
    {
        ITicketStore tickets = new PgTicketStore(new Factory(app.AppConnection));
        var draft = await tickets.CreateDraftAsync("Order 1002 is late", "high");
        Assert.Contains(await tickets.DraftsAsync(), d => d.Id == draft);

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => tickets.ApproveAsync(draft)));

        Assert.True(Assert.Single(results, r => r is not null) > 5000);
        Assert.DoesNotContain(await tickets.DraftsAsync(), d => d.Id == draft);
    }

    private sealed class Factory(string connection) : IDbContextFactory<DocQaDbContext>
    {
        public DocQaDbContext CreateDbContext() =>
            new(new DbContextOptionsBuilder<DocQaDbContext>().UseNpgsql(connection, n => n.UseVector()).Options);
    }
}
