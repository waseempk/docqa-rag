using System.Net.Http.Json;
using System.Text.Json;
using DocQa.Infrastructure.Data;
using DocQa.Worker;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using Testcontainers.PostgreSql;

namespace DocQa.IntegrationTests;

/// <summary>The real app and a real database. Only the AI model is faked, so tests are free and repeatable.</summary>
public sealed class AppFixture : IAsyncLifetime
{
    private const string AdminEmail = "admin@test.local";
    public const string Password = "integration-test-password";
    public const string SupportKey = "test-support-key";

    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("pgvector/pgvector:pg17").Build();
    private WebApplicationFactory<Program> _app = null!;
    private IHost _worker = null!;
    private readonly string _secrets = Directory.CreateTempSubdirectory("docqa-secrets").FullName;

    /// <summary>The limited account, the same one the app and the worker use.</summary>
    public string AppConnection { get; private set; } = null!;
    public string AdminConnection => _db.GetConnectionString();

    public HttpClient Admin { get; private set; } = null!;
    public HttpClient Owner { get; private set; } = null!;
    public HttpClient Member { get; private set; } = null!;
    public HttpClient Outsider { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        await _db.StartAsync();
        AppConnection = new NpgsqlConnectionStringBuilder(AdminConnection)
        {
            Username = "docqa_app", Password = "it's a \"test\" password"   // quotes, to prove they are escaped
        }.ConnectionString;
        await DatabaseSetup.RunAsync(AdminConnection, AppConnection);
        await DatabaseSetup.RunAsync(AdminConnection, AppConnection);   // every start runs it again

        var worker = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing" });
        worker.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Postgres"] = AppConnection,
            ["OpenAI:ApiKey"] = "not-a-real-key",
            ["Secrets:KeysPath"] = _secrets, ["Secrets:ReadOnly"] = "true",
            ["Ai:Chat:Provider"] = "OpenAI", ["Ai:Chat:Model"] = "fake",
            ["Ai:Embeddings:Provider"] = "OpenAI", ["Ai:Embeddings:Model"] = "fake",
            ["Rag:Chunking:Size"] = "600", ["Rag:Chunking:Overlap"] = "100"
        });
        worker.Services.AddIngestion(worker.Configuration);
        FakeProvider.Replace(worker.Services);
        _worker = worker.Build();
        await _worker.StartAsync();

        _app = new WebApplicationFactory<Program>().WithWebHostBuilder(web =>
        {
            web.UseEnvironment("Testing");   // so your user secrets are not loaded
            web.UseSetting("ConnectionStrings:Postgres", AppConnection);
            web.UseSetting("OpenAI:ApiKey", "not-a-real-key");
            web.UseSetting("Secrets:KeysPath", _secrets);
            foreach (var part in new[] { "Chat", "Embeddings" })
            {
                web.UseSetting($"Ai:{part}:Provider", "OpenAI");
                web.UseSetting($"Ai:{part}:Model", "fake");
            }
            web.UseSetting("Api:Key", "test-service-key");
            web.UseSetting("Api:SupportKey", SupportKey);
            web.UseSetting("RateLimit:LoginPerMinute", "1000");   // all tests share one address
            web.UseSetting("RateLimit:AskPerMinute", "1000");
            web.UseSetting("Limits:ChatsPerUser", "30");
            web.UseSetting("Limits:StorageMbPerUser", "1");
            web.UseSetting("Limits:QuestionsPerDay", "5");
            web.UseSetting("Admin:Email", AdminEmail);
            web.UseSetting("Admin:Password", Password);
            web.ConfigureTestServices(FakeProvider.Replace);
        });

        Admin = await SignInAsync(AdminEmail, Password);
        Owner = await CreateUserAsync("owner@test.local", canCreateChats: true);
        Member = await CreateUserAsync("member@test.local", canCreateChats: false);
        Outsider = await CreateUserAsync("outsider@test.local", canCreateChats: false);
    }

    public async Task DisposeAsync()
    {
        await _worker.StopAsync();
        _worker.Dispose();
        await _app.DisposeAsync();
        await _db.DisposeAsync();
        Directory.Delete(_secrets, true);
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
        const string chosenByAdmin = "chosen-by-the-admin";
        (await Admin.PostAsJsonAsync("/api/admin/users",
            new { email, displayName = email, password = chosenByAdmin, isAdmin = false, canCreateChats })).EnsureSuccessStatusCode();
        var client = await SignInAsync(email, chosenByAdmin);
        (await client.PostAsJsonAsync("/api/auth/password",
            new { currentPassword = chosenByAdmin, newPassword = Password })).EnsureSuccessStatusCode();
        return client;
    }

    public static async Task<JsonElement> JsonAsync(HttpClient client, string url) =>
        await client.GetFromJsonAsync<JsonElement>(url);

    /// <summary>Picks people from the list by email, the way the page does.</summary>
    public static async Task AddMembersAsync(HttpClient owner, string? chatId, params string[] emails)
    {
        var userIds = (await JsonAsync(owner, "/api/people")).EnumerateArray()
            .Where(p => emails.Contains(p.GetProperty("email").GetString())).Select(p => p.GetProperty("id").GetString()).ToList();
        (await owner.PostAsJsonAsync($"/api/chats/{chatId}/members", new { userIds })).EnsureSuccessStatusCode();
    }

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
            var status = chat.GetProperty("documents")[0].GetProperty("status").GetString();
            if (status == "Ready")
                return id;
            if (status == "Failed")
                throw new InvalidOperationException("The document failed: " + chat);
            await Task.Delay(200);
        }
        throw new TimeoutException("The document was not embedded.");
    }
}
