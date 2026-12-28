using System.Net;
using System.Net.Http.Json;

namespace DocQa.IntegrationTests;

public class PermissionTests(AppFixture app) : IClassFixture<AppFixture>
{
    private async Task<string> ChatWithMemberAsync(string fileName, string text)
    {
        var id = await app.CreateChatAsync(fileName, text);
        await AppFixture.AddMembersAsync(app.Owner, id, "member@test.local");
        return id;
    }

    private static Task<HttpResponseMessage> Ask(HttpClient client, string chatId) =>
        client.PostAsJsonAsync($"/api/chats/{chatId}/ask", new { question = "What do the documents say?" });

    [Theory]
    [InlineData("/api/chats")]
    [InlineData("/api/admin/users")]
    [InlineData("/api/auth/me")]
    public async Task Signed_out_visitors_are_refused(string url) =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await app.Anonymous().GetAsync(url)).StatusCode);

    [Fact]
    public async Task Only_admins_manage_users() =>
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Owner.GetAsync("/api/admin/users")).StatusCode);

    [Fact]
    public async Task A_chat_only_user_cannot_create_a_chat() =>
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Member.PostAsJsonAsync("/api/chats", new { name = "x" })).StatusCode);

    [Fact]
    public async Task A_member_can_ask_but_not_upload_or_delete()
    {
        var id = await ChatWithMemberAsync("member.txt", "Member text");
        var form = new MultipartFormDataContent { { new StringContent("x"), "file", "x.txt" } };

        Assert.Equal(HttpStatusCode.OK, (await Ask(app.Member, id)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Member.PostAsync($"/api/chats/{id}/documents", form)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Member.DeleteAsync($"/api/chats/{id}")).StatusCode);
    }

    [Fact]
    public async Task Someone_outside_a_chat_cannot_tell_it_exists()
    {
        var id = await app.CreateChatAsync("hidden.txt", "Hidden text");

        foreach (var client in new[] { app.Outsider, app.Admin })   // an admin who isn't a member is outside too
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/chats/{id}")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/api/chats/{id}/conversations")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await Ask(client, id)).StatusCode);
        }
    }

    [Fact]
    public async Task The_model_only_receives_documents_of_the_chat_being_asked()
    {
        var mine = await ChatWithMemberAsync("mine.txt", "Apples are green.");
        await app.CreateChatAsync("other.txt", "The launch code is Bluebird.");

        var answer = await (await Ask(app.Member, mine)).Content.ReadAsStringAsync();

        Assert.Contains("Apples are green.", answer);
        Assert.DoesNotContain("Bluebird", answer);
    }

    [Fact]
    public async Task History_is_private_to_each_member()
    {
        var id = await ChatWithMemberAsync("history.txt", "History text");
        await (await Ask(app.Member, id)).Content.ReadAsStringAsync();

        Assert.Equal(1, (await AppFixture.JsonAsync(app.Member, $"/api/chats/{id}/conversations")).GetArrayLength());
        Assert.Equal(0, (await AppFixture.JsonAsync(app.Owner, $"/api/chats/{id}/conversations")).GetArrayLength());
    }

    [Fact]
    public async Task A_removed_member_loses_access_at_once()
    {
        var id = await ChatWithMemberAsync("removed.txt", "Removed text");
        var memberId = (await AppFixture.JsonAsync(app.Member, "/api/auth/me")).GetProperty("id").GetString();

        (await app.Owner.DeleteAsync($"/api/chats/{id}/members/{memberId}")).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.NotFound, (await app.Member.GetAsync($"/api/chats/{id}")).StatusCode);
    }

    [Fact]
    public async Task A_user_created_in_a_chat_can_only_ask_and_can_be_added_to_other_chats()
    {
        var id = await app.CreateChatAsync("welcome.txt", "Welcome text");
        var url = $"/api/chats/{id}/members/new";
        // The extra fields are an attempt to get more rights. They must be ignored.
        var person = new { email = "fresh@test.local", displayName = "Fresh", password = "chosen-by-the-owner", isAdmin = true, canCreateChats = true };

        Assert.Equal(HttpStatusCode.NotFound, (await app.Member.PostAsJsonAsync(url, person)).StatusCode);   // not in this chat
        await AppFixture.AddMembersAsync(app.Owner, id, "member@test.local");
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Member.PostAsJsonAsync(url, person)).StatusCode);

        (await app.Owner.PostAsJsonAsync(url, person)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await app.Owner.PostAsJsonAsync(url, person)).StatusCode);

        var user = (await AppFixture.JsonAsync(app.Admin, "/api/admin/users")).EnumerateArray()
            .Single(u => u.GetProperty("email").GetString() == "fresh@test.local");
        Assert.Equal((false, false, true), (user.GetProperty("isAdmin").GetBoolean(), user.GetProperty("canCreateChats").GetBoolean(),
            user.GetProperty("mustChangePassword").GetBoolean()));
        Assert.Contains("fresh@test.local", (await AppFixture.JsonAsync(app.Owner, "/api/people")).ToString());   // to choose in other chats

        var chats = $"/api/admin/users/{user.GetProperty("id").GetString()}/chats";
        Assert.Contains("welcome.txt", (await AppFixture.JsonAsync(app.Admin, chats)).ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await app.Owner.GetAsync(chats)).StatusCode);
    }

    [Fact]
    public async Task Disabling_a_user_ends_their_session()
    {
        var client = await app.CreateUserAsync("leaver@test.local", canCreateChats: false);
        var id = (await AppFixture.JsonAsync(client, "/api/auth/me")).GetProperty("id").GetString();

        (await app.Admin.PutAsJsonAsync($"/api/admin/users/{id}",
            new { displayName = "Leaver", isAdmin = false, canCreateChats = false, isActive = false })).EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task A_change_without_the_custom_header_is_rejected()
    {
        var client = await app.SignInAsync("owner@test.local");
        client.DefaultRequestHeaders.Remove("X-Requested-With");

        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/chats", new { name = "forged" })).StatusCode);
    }
}
