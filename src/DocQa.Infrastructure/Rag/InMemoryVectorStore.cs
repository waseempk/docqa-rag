using System.Numerics.Tensors;
using DocQa.Application.Rag;

namespace DocQa.Infrastructure.Rag;

public class InMemoryVectorStore : IVectorStore
{
    private readonly List<Chunk> _chunks = [];

    public int Count => _chunks.Count;
    public IReadOnlyList<Chunk> All => _chunks;

    public void Add(Chunk chunk) => _chunks.Add(chunk);

    // Compare the query with every chunk, keep the k highest scores.
    public IReadOnlyList<(Chunk Chunk, float Score)> Search(ReadOnlyMemory<float> query, int k = 4)
        => _chunks
            .Select(c => (Chunk: c, Score: TensorPrimitives.CosineSimilarity(query.Span, c.Vector.Span)))
            .OrderByDescending(x => x.Score)
            .Take(k)
            .ToList();
}
