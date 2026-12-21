using Microsoft.Extensions.AI;

namespace DocQa.Infrastructure.AI;

/// <summary>
/// One AI vendor. The rest of the app only sees IChatClient / IEmbeddingGenerator,
/// so supporting a new vendor means adding one implementation of this interface.
/// </summary>
public interface IAiProvider
{
    string Name { get; }

    IChatClient CreateChatClient(AiModelOptions options, string apiKey);

    IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(AiModelOptions options, string apiKey);
}
