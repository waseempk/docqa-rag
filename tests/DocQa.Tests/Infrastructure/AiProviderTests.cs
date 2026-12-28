using System.Net;
using System.Text;
using System.Text.Json;
using DocQa.Infrastructure.AI;
using DocQa.Infrastructure.AI.Providers;
using Microsoft.Extensions.AI;

namespace DocQa.Tests.Infrastructure;

/// <summary>What really goes over the wire, seen by a small web server that plays the vendor.</summary>
public class AiProviderTests
{
    private const string OpenAiReply = """{"id":"x","object":"chat.completion","created":1,"model":"m","choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"SPECIFIC"}}],"usage":{"prompt_tokens":30,"completion_tokens":4,"total_tokens":34}}""";
    private const string ClaudeReply = """{"id":"msg_1","type":"message","role":"assistant","model":"claude-opus-5-6","content":[{"type":"text","text":"SPECIFIC"}],"stop_reason":"end_turn","stop_sequence":null,"usage":{"input_tokens":30,"output_tokens":4}}""";

    private static readonly ChatOptions Short = new() { Temperature = 0f, MaxOutputTokens = 5 };

    [Fact]
    public async Task Claude_gets_room_to_think_and_no_temperature()
    {
        using var server = new Server(200, ClaudeReply);
        Environment.SetEnvironmentVariable("ANTHROPIC_BASE_URL", server.Address);
        try
        {
            var client = new AnthropicProvider().CreateChatClient(new AiConnection("test-key"), "claude-opus-5-6");
            var reply = await client.GetResponseAsync("Sort this", Short);

            var (headers, body) = await server.Request;
            Assert.True(headers["Authorization"] == "Bearer test-key", "another credential than the given key was sent");
            Assert.Equal(4005, body.GetProperty("max_tokens").GetInt32());
            Assert.Equal("low", body.GetProperty("output_config").GetProperty("effort").GetString());
            Assert.False(body.TryGetProperty("temperature", out _));
            Assert.Equal("SPECIFIC", reply.Text);
            Assert.Equal((30, 4), (reply.Usage!.InputTokenCount, reply.Usage.OutputTokenCount));
        }
        finally
        {
            Environment.SetEnvironmentVariable("ANTHROPIC_BASE_URL", null);
        }
    }

    [Fact]
    public async Task A_local_server_is_called_at_its_own_address()
    {
        using var server = new Server(200, OpenAiReply);
        var client = new LocalProvider().CreateChatClient(new AiConnection(null, server.Address + "/v1"), "llama");
        var reply = await client.GetResponseAsync("Sort this", Short);

        var (_, body) = await server.Request;
        Assert.Equal("llama", body.GetProperty("model").GetString());
        Assert.Equal(0, body.GetProperty("temperature").GetDouble());
        Assert.Equal(34, reply.Usage!.TotalTokenCount);
    }

    [Fact]
    public async Task A_local_model_that_cannot_see_does_not_stop_the_document()
    {
        using var server = new Server(400, """{"error":{"message":"no images"}}""");
        var local = new LocalProvider().CreateChatClient(new AiConnection(null, server.Address + "/v1"), "llama");
        var client = new ResilientChatClient(local, TimeSpan.FromSeconds(10), isHosted: false);

        await Assert.ThrowsAsync<PictureRefusedException>(() =>
            client.GetResponseAsync([new ChatMessage(ChatRole.User, [new DataContent(new byte[] { 1 }, "image/jpeg")])]));
    }

    [Theory]
    [InlineData("OpenAI", "gpt-4o-mini", 0.15)]
    [InlineData("OpenAI", "gpt-4o-mini-2024-07-18", 0.15)]
    [InlineData("Local", "anything", 0)]
    public void Known_models_have_a_price(string provider, string model, double price) =>
        Assert.Equal((decimal)price, ModelPrices.Find(provider, model)!.Value.In);

    [Fact]
    public void An_unknown_model_has_no_price() => Assert.Null(ModelPrices.Find("OpenAI", "gpt-99"));

    [Fact]
    public void A_key_never_ends_up_in_a_log() => Assert.DoesNotContain("secret", new AiConnection("secret").ToString());

    private sealed class Server : IDisposable
    {
        private readonly HttpListener _listener = new();
        public string Address { get; }
        public Task<(WebHeaderCollection Headers, JsonElement Body)> Request { get; }

        public Server(int status, string reply)
        {
            using (var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0))
            {
                probe.Start();
                Address = $"http://localhost:{((IPEndPoint)probe.LocalEndpoint).Port}";
            }
            _listener.Prefixes.Add(Address + "/");
            _listener.Start();
            Request = Task.Run(async () =>
            {
                var context = await _listener.GetContextAsync();
                var headers = new WebHeaderCollection { context.Request.Headers };   // a copy, the original is emptied at the end
                var body = await JsonSerializer.DeserializeAsync<JsonElement>(context.Request.InputStream);
                context.Response.StatusCode = status;
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(reply));
                context.Response.Close();
                return (headers, body);
            });
        }

        public void Dispose() => _listener.Close();
    }
}
