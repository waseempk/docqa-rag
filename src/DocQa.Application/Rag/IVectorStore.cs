namespace DocQa.Application.Rag;

/// <summary>Where embedded chunks are kept and searched. Implemented in Infrastructure.</summary>
public interface IVectorStore
{
    int Count { get; }
    IReadOnlyList<Chunk> All { get; }

    void Add(Chunk chunk);

    IReadOnlyList<(Chunk Chunk, float Score)> Search(ReadOnlyMemory<float> query, int k = 4);
}
