using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DocQa.IntegrationTests;

public class AiSettingsTests(AppFixture app) : IClassFixture<AppFixture>
{
    private const string Key = "sk-test-0123456789-abcdefgh-WXYZ";

    private static object Models(string chatProvider = "OpenAI", string chat = "fake", string searchProvider = "OpenAI", string search = "fake", decimal priceIn = 1, decimal priceOut = 2) => new
    {
        chat = new { provider = chatProvider, model = chat, priceIn, priceOut },
        embeddings = new { provider = searchProvider, model = search, priceIn = 0.5m, priceOut = 0 }
    };

    private async Task SetModelsAsync(object models)
    {
        var response = await app.Admin.PutAsJsonAsync("/api/admin/ai/models", models);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    private Task<HttpResponseMessage> ConnectAsync(string provider, string? apiKey = null, string? endpoint = null) =>
        app.Admin.PutAsJsonAsync($"/api/admin/ai/connections/{provider}", new { apiKey, endpoint });

    private async Task<string> AskAsync(string chat, string question)
    {
        // A new person each time, because of the daily limit.
        var email = $"{Guid.NewGuid():N}@test.local";
        var person = await app.CreateUserAsync(email, canCreateChats: false);
        await AppFixture.AddMembersAsync(app.Owner, chat, email);
        return await (await person.PostAsJsonAsync($"/api/chats/{chat}/ask", new { question })).Content.ReadAsStringAsync();
    }

    private async Task<List<JsonElement>> UsageOfAsync(string key)
    {
        var day = DateTime.UtcNow.ToString("yyyy-MM-dd");
        var usage = await AppFixture.JsonAsync(app.Admin, $"/api/admin/usage?from={day}&to={day}&timeZone=UTC");
        return usage.GetProperty("rows").EnumerateArray().Where(r => r.GetProperty("key").GetString() == key).ToList();
    }

    private DocQaDbContext Db() => new Factory(app.AppConnection).CreateDbContext();

    [Theory]
    [InlineData("GET", "/api/admin/ai")]
    [InlineData("PUT", "/api/admin/ai/connections/OpenAI")]
    [InlineData("DELETE", "/api/admin/ai/connections/OpenAI")]
    [InlineData("GET", "/api/admin/ai/connections/OpenAI/models?embeddings=false")]
    [InlineData("PUT", "/api/admin/ai/models")]
    [InlineData("GET", "/api/admin/usage?from=2026-01-01&to=2026-01-02&timeZone=UTC")]
    public async Task Only_an_admin_sees_or_changes_settings_and_costs(string method, string url)
    {
        foreach (var client in new[] { app.Owner, app.Member })
        {
            var request = new HttpRequestMessage(new HttpMethod(method), url);
            if (method == "PUT")
                request.Content = JsonContent.Create(new { });
            Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(request)).StatusCode);
        }
    }

    [Fact]
    public async Task A_key_is_encrypted_and_never_comes_back()
    {
        (await ConnectAsync("Anthropic", Key)).EnsureSuccessStatusCode();

        var settings = (await AppFixture.JsonAsync(app.Admin, "/api/admin/ai")).ToString();
        Assert.DoesNotContain(Key, settings);
        Assert.Contains("\"keyHint\":\"WXYZ\"", settings);
        Assert.DoesNotContain(Key, (await AppFixture.JsonAsync(app.Admin, "/api/admin/audit")).ToString());

        await using var db = Db();
        var stored = (await db.AiConnections.SingleAsync(c => c.Provider == "Anthropic")).ProtectedKey!;
        Assert.DoesNotContain(Key[..12], stored);
        Assert.DoesNotContain("WXYZ", stored);

        // A refused key leaves the working one alone, and nothing from the service is repeated.
        var refused = await ConnectAsync("Anthropic", "refused-key");
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.DoesNotContain("secret details", await refused.Content.ReadAsStringAsync());
        Assert.Contains("WXYZ", (await AppFixture.JsonAsync(app.Admin, "/api/admin/ai")).ToString());
    }

    [Fact]
    public async Task Models_are_listed_with_prices_even_before_a_provider_is_set_up()
    {
        await app.Admin.DeleteAsync("/api/admin/ai/connections/Anthropic");
        var known = await AppFixture.JsonAsync(app.Admin, "/api/admin/ai/connections/Anthropic/models?embeddings=false");
        Assert.True(known.GetArrayLength() > 3);
        Assert.All(known.EnumerateArray(), m => Assert.StartsWith("claude", m.GetProperty("id").GetString()));
        Assert.All(known.EnumerateArray(), m => Assert.True(m.GetProperty("priceIn").GetDecimal() > 0));

        var offered = await AppFixture.JsonAsync(app.Admin, "/api/admin/ai/connections/OpenAI/models?embeddings=false");
        Assert.DoesNotContain("whisper-1", offered.ToString());
        Assert.Contains("gpt-4o-mini", offered.ToString());
    }

    [Theory]
    [InlineData("not an address")]
    [InlineData("file:///etc/passwd")]
    [InlineData("http://user:pass@example.test/v1")]
    [InlineData("http://169.254.169.254/latest")]
    [InlineData("http://[::ffff:169.254.169.254]/latest")]
    public async Task A_wrong_server_address_is_refused(string endpoint) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await ConnectAsync("Local", endpoint: endpoint)).StatusCode);

    [Fact]
    public async Task A_stored_key_is_never_sent_to_another_server()
    {
        (await ConnectAsync("Local", "key-of-server-one", "http://one.test/v1")).EnsureSuccessStatusCode();
        (await ConnectAsync("Local", endpoint: "http://one.test/v1")).EnsureSuccessStatusCode();   // kept
        (await ConnectAsync("Local", endpoint: "http://two.test/v1")).EnsureSuccessStatusCode();

        Assert.Equal(["key-of-server-one", "key-of-server-one"],
            FakeProvider.Seen.Where(c => c.Endpoint == "http://one.test/v1").Take(2).Select(c => c.ApiKey));
        Assert.All(FakeProvider.Seen.Where(c => c.Endpoint == "http://two.test/v1"), c => Assert.Null(c.ApiKey));
    }

    [Fact]
    public async Task Tokens_and_cost_are_counted_for_the_right_chat_and_stay_when_the_price_changes()
    {
        await SetModelsAsync(Models());
        var one = await app.CreateChatAsync("cost-one.txt", "The office opened in 1999.");
        var two = await app.CreateChatAsync("cost-two.txt", "The office closed in 2009.");

        Assert.Contains("1999", await AskAsync(one, "When did it open?"));

        // The check, the answer and the name of the conversation, plus the question's embedding.
        var rows = await UsageOfAsync(one);
        Assert.Equal(4, rows.Sum(r => r.GetProperty("calls").GetInt32()));
        Assert.Equal(3 * FakeModel.TokensIn + 7, rows.Sum(r => r.GetProperty("inputTokens").GetInt64()));
        Assert.Equal(3 * FakeModel.TokensOut, rows.Sum(r => r.GetProperty("outputTokens").GetInt64()));
        var cost = (3 * (100 * 1m + 10 * 2m) + 7 * 0.5m) / 1_000_000;
        Assert.Equal(cost, rows.Sum(r => r.GetProperty("costUsd").GetDecimal()));
        Assert.Empty(await UsageOfAsync(two));
        Assert.NotEmpty(await UsageOfAsync("documents"));

        await SetModelsAsync(Models(priceIn: 1000, priceOut: 1000));
        Assert.Equal(cost, (await UsageOfAsync(one)).Sum(r => r.GetProperty("costUsd").GetDecimal()));

        // The cost of a deleted chat still counts, but its name is gone.
        (await app.Owner.DeleteAsync($"/api/chats/{one}")).EnsureSuccessStatusCode();
        Assert.NotEmpty(await UsageOfAsync(one));
        var day = DateTime.UtcNow.ToString("yyyy-MM-dd");
        var names = (await AppFixture.JsonAsync(app.Admin, $"/api/admin/usage?from={day}&to={day}&timeZone=UTC")).GetProperty("names");
        Assert.Equal("Deleted chat", names.GetProperty(one).GetString());
    }

    [Fact]
    public async Task Another_provider_answers_without_a_restart()
    {
        (await ConnectAsync("Anthropic", Key)).EnsureSuccessStatusCode();
        await SetModelsAsync(Models("Anthropic", "claude-opus-5-6"));
        try
        {
            var chat = await app.CreateChatAsync("provider.txt", "The sky is green.");
            Assert.Contains("green", await AskAsync(chat, "What colour is the sky?"));
            Assert.Contains(await UsageOfAsync(chat), r => r.GetProperty("model").GetString() == "claude-opus-5-6");

            var remove = await app.Admin.DeleteAsync("/api/admin/ai/connections/Anthropic");
            Assert.Equal(HttpStatusCode.BadRequest, remove.StatusCode);   // it is in use
        }
        finally
        {
            await SetModelsAsync(Models());
        }
    }

    [Fact]
    public async Task A_new_search_model_prepares_every_document_again()
    {
        var chat = await app.CreateChatAsync("search-model.txt", "The key is under the mat.");
        (await ConnectAsync("Local", endpoint: "http://one.test/v1")).EnsureSuccessStatusCode();

        // Its vectors have 3 numbers, and the database stores 1536.
        await SetModelsAsync(Models(searchProvider: "Local", search: "small"));
        for (var i = 0; ; i++)
        {
            if ((await AppFixture.JsonAsync(app.Admin, "/api/admin/ai")).GetProperty("documentsToRefresh").GetInt32() == 0)
                break;
            Assert.True(i < 150, "the documents were not prepared again");
            await Task.Delay(200);
        }

        await using var db = Db();
        Assert.All(await db.LibraryDocuments.Where(d => d.Status == DocumentStatus.Ready).ToListAsync(), d => Assert.Equal("Local:small", d.EmbeddingModel));
        Assert.Contains("under the mat", await AskAsync(chat, "Where is the key?"));

        foreach (var (provider, model) in new[] { ("Anthropic", "any"), ("Local", "too-long"), ("Nobody", "any") })
            Assert.Equal(HttpStatusCode.BadRequest,
                (await app.Admin.PutAsJsonAsync("/api/admin/ai/models", Models(searchProvider: provider, search: model))).StatusCode);
    }

    [Theory]
    [InlineData("from=2026-01-02&to=2026-01-01&timeZone=UTC")]
    [InlineData("from=2020-01-01&to=2026-01-01&timeZone=UTC")]
    [InlineData("from=2026-01-01&to=2026-01-02&timeZone=Nowhere")]
    public async Task A_wrong_period_is_refused(string query) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await app.Admin.GetAsync("/api/admin/usage?" + query)).StatusCode);

    [Fact]
    public async Task Days_follow_the_time_zone_of_the_reader()
    {
        var id = Guid.NewGuid();
        await using (var db = Db())
        {
            db.AiUsage.Add(new AiUsageRow { At = new(2025, 3, 1, 22, 30, 0, TimeSpan.Zero), Source = "chat", ChatId = id, Provider = "P", Model = "M", InputTokens = 1 });
            await db.SaveChangesAsync();
        }

        var usage = await AppFixture.JsonAsync(app.Admin, "/api/admin/usage?from=2025-03-01&to=2025-03-03&timeZone=Asia/Karachi");
        Assert.Equal("2025-03-02T00", usage.GetProperty("rows")[0].GetProperty("bucket").GetString());   // half past three at night
    }
}
