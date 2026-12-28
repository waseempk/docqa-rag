using Anthropic;
using Microsoft.Extensions.AI;

namespace DocQa.Infrastructure.AI.Providers;

/// <summary>Claude models. Anthropic has no embedding models, so searching needs another provider.</summary>
public class AnthropicProvider : IAiProvider
{
    public const string ProviderName = "Anthropic";

    public string Name => ProviderName;
    public bool NeedsKey => true;
    public bool HasEmbeddings => false;
    public TimeSpan Timeout => TimeSpan.FromSeconds(60);

    public IChatClient CreateChatClient(AiConnection connection, string model) =>
        Create(connection).AsIChatClient(model).AsBuilder().ConfigureOptions(ThinkingModels.Adjust).Build();

    public IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(AiConnection connection, string model) =>
        throw new NotSupportedException("Anthropic has no embedding models.");

    public async Task<IReadOnlyList<string>> ListModelsAsync(AiConnection connection, CancellationToken ct) =>
        (await Create(connection).Models.List(new() { Limit = 1000 }, ct)).Items.Select(m => m.ID).ToList();

    private static AnthropicClient Create(AiConnection connection) => new() { ApiKey = connection.ApiKey };
}
