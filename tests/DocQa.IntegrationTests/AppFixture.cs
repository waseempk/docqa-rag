using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Testcontainers.PostgreSql;

namespace DocQa.IntegrationTests;

/// <summary>The real app and a real database. Only the AI model is faked, so tests are free and repeatable.</summary>
public sealed class AppFixture : IAsyncLifetime
{
    private const string AdminEmail = "admin@test.local";
    private const string Password = "integration-test-password";

    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder().WithImage("pgvector/pgvector:pg17").Build();
    private WebApplicationFactory<Program> _app = null!;

    public HttpClient Admin { get; private set; } = null!;
    public HttpClient Owner { get; private set; } = null!;
    public HttpClient Member { get; private set; } = null!;
    public HttpClient Outsider { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _db.StartAsync();

        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseEnvironment("Testing");   // so your user secrets are not loaded
            web.UseSetting("ConnectionStrings:Postgres", _db.GetConnectionString());
            web.UseSetting("OpenAI:ApiKey", "not-a-real-key");
            web.UseSetting("Api:Key", "test-service-key");
            web.UseSetting("Api:SupportKey", "test-support-key");
            web.UseSetting("Admin:Email", AdminEmail);
            web.UseSetting("Admin:Password", Password);
            web.ConfigureTestServices(services =>
            {
                services.AddSingleton<IChatClient, FakeModel>();
                services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>, FakeEmbeddings>();
            });
        });

        Admin = await SignInAsync(AdminEmail, Password);
        Owner = await CreateUserAsync("owner@test.local", canCreateChats: true);
        Member = await CreateUserAsync("member@test.local", canCreateChats: false);
        Outsider = await CreateUserAsync("outsider@test.local", canCreateChats: false);
    }

    public async Task DisposeAsync()
    {
        await _app.DisposeAsync();
        await _db.DisposeAsync();
    }

    public HttpClient Anonymous()
    {
        var client = _app.CreateClient();
        client.DefaultRequestHeaders.Add("X-Requested-With", "docqa");
        return client;
    }

    public async Task<HttpClient> SignInAsync(string email, string password = Password)
    {
        var client = Anonymous();
        (await client.PostAsJsonAsync("/api/auth/login", new { email, password })).EnsureSuccessStatusCode();
        return client;
    }

    public async Task<HttpClient> CreateUserAsync(string email, bool canCreateChats)
    {
        (await Admin.PostAsJsonAsync("/api/admin/users",
            new { email, displayName = email, password = Password, isAdmin = false, canCreateChats })).EnsureSuccessStatusCode();
        return await SignInAsync(email);
    }

    public static async Task<JsonElement> JsonAsync(HttpClient client, string url) =>
        await client.GetFromJsonAsync<JsonElement>(url);

    /// <summary>A chat owned by Owner, holding one document that has finished embedding.</summary>
    public async Task<string> CreateChatAsync(string fileName, string text)
    {
        var created = await Owner.PostAsJsonAsync("/api/chats", new { name = fileName });
        created.EnsureSuccessStatusCode();
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetString()!;

        var form = new MultipartFormDataContent { { new StringContent(text), "file", fileName } };
        (await Owner.PostAsync($"/api/chats/{id}/documents", form)).EnsureSuccessStatusCode();

        for (var i = 0; i < 100; i++)
        {
            var chat = await JsonAsync(Owner, $"/api/chats/{id}");
            if (chat.GetProperty("documents")[0].GetProperty("status").GetString() == "Ready")
                return id;
            await Task.Delay(100);
        }
        throw new TimeoutException("The document was not embedded.");
    }
}
