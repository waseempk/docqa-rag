using Microsoft.Extensions.AI;

namespace DocQa.Infrastructure.AI;

/// <summary>
/// One AI vendor. The rest of the app only sees IChatClient / IEmbeddingGenerator,
/// so supporting a new vendor means adding one implementation of this interface.
/// </summary>
public interface IAiProvider
{
    string Name { get; }
    bool NeedsKey { get; }
    bool HasEmbeddings { get; }

    /// <summary>For one attempt at one call. A local model may first have to be loaded into memory.</summary>
    TimeSpan Timeout { get; }

    IChatClient CreateChatClient(AiConnection connection, string model);
    IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(AiConnection connection, string model);

    /// <summary>Free of charge, so it also serves to check a key or an address.</summary>
    Task<IReadOnlyList<string>> ListModelsAsync(AiConnection connection, CancellationToken ct);
}
