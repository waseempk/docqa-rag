using Microsoft.Extensions.AI;

namespace DocQa.Application.Rag;

/// <summary>Finds the chunks closest to a piece of text. Shared by /ask and the agent's SearchDocuments tool.</summary>
public class Retriever(
    IEmbeddingGenerator<string, Embedding<float>> embedder,
    IVectorStore store,
    RagOptions options)
{
    public async Task<IReadOnlyList<(Chunk Chunk, float Score)>> SearchAsync(string query, CancellationToken ct = default)
    {
        var vector = await embedder.GenerateVectorAsync(query, cancellationToken: ct);
        return await store.SearchAsync(vector, options.TopK, ct);
    }
}
