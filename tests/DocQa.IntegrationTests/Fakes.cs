using System.Collections.Concurrent;
using DocQa.Application.AI;
using DocQa.Infrastructure.AI;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace DocQa.IntegrationTests;

/// <summary>
/// Every text gets the same vector, so every chunk matches every question equally.
/// That way only the chat filter can keep one chat's documents away from another.
/// </summary>
public sealed class FakeEmbeddings(int size = 1536) : IEmbeddingGenerator<string, Embedding<float>>
{
    public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(new GeneratedEmbeddings<Embedding<float>>(values.Select(_ =>
        {
            var vector = new float[size];
            vector[0] = 1;
            return new Embedding<float>(vector);
        })) { Usage = new UsageDetails { InputTokenCount = 7 } });

    public object? GetService(Type serviceType, object? serviceKey = null) => null;
    public void Dispose() { }
}

/// <summary>Answers with everything it was given, so a test can see exactly what reached the model.</summary>
public sealed class FakeModel : IChatClient
{
    public const int TokensIn = 100;
    public const int TokensOut = 10;

    private static UsageDetails Usage => new() { InputTokenCount = TokensIn, OutputTokenCount = TokensOut };

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, messages.Last().Text)) { Usage = Usage });

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        yield return new ChatResponseUpdate(ChatRole.Assistant, messages.Last().Text);
        yield return new ChatResponseUpdate(ChatRole.Assistant, [new UsageContent(Usage)]);
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;
    public void Dispose() { }
}

/// <summary>Stands in for a vendor. Everything of ours around it, such as the recording of usage, is real.</summary>
public sealed class FakeProvider(string name, bool needsKey, int vectorSize) : IAiProvider
{
    /// <summary>What was sent where: the address and the key.</summary>
    public static readonly ConcurrentQueue<AiConnection> Seen = new();

    public string Name => name;
    public bool NeedsKey => needsKey;
    public bool HasEmbeddings => vectorSize > 0;
    public TimeSpan Timeout => TimeSpan.FromSeconds(10);

    public IChatClient CreateChatClient(AiConnection connection, string model) => new FakeModel();
    public IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(AiConnection connection, string model) =>
        new FakeEmbeddings(model == "too-long" ? 3072 : vectorSize);

    public Task<IReadOnlyList<string>> ListModelsAsync(AiConnection connection, CancellationToken ct)
    {
        Seen.Enqueue(connection);
        return connection.ApiKey == "refused-key" ? throw new HttpRequestException("secret details")
            : Task.FromResult<IReadOnlyList<string>>(["gpt-4o-mini", "claude-opus-5-6", "whisper-1", "some-embed-model"]);
    }

    public static void Replace(IServiceCollection services)
    {
        services.RemoveAll<IAiProvider>();
        services.AddSingleton<IAiProvider>(new FakeProvider("OpenAI", true, 1536));
        services.AddSingleton<IAiProvider>(new FakeProvider("Anthropic", true, 0));
        services.AddSingleton<IAiProvider>(new FakeProvider("Local", false, 3));
    }
}

public sealed class FakeModels(string embeddingModel = "OpenAI:fake") : IAiModels
{
    public string EmbeddingModel { get; set; } = embeddingModel;
    public ValueTask<string> EmbeddingModelAsync(CancellationToken ct) => new(EmbeddingModel);
    public ValueTask<decimal> ChatCostAsync(long tokensIn, long tokensOut, CancellationToken ct) => new(0m);
}

public sealed class Factory(string connection) : IDbContextFactory<DocQaDbContext>
{
    public DocQaDbContext CreateDbContext() =>
        new(new DbContextOptionsBuilder<DocQaDbContext>().UseNpgsql(connection, n => n.UseVector()).Options);
}
