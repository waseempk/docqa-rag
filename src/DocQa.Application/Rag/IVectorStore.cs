namespace DocQa.Application.Rag;

/// <summary>Where embedded chunks are kept and searched. Implemented in Infrastructure.</summary>
public interface IVectorStore
{
    Task<IReadOnlyList<Chunk>> GetAllAsync(CancellationToken ct = default);

    /// <summary>The version stored for a document, or null if the document isn't stored.</summary>
    Task<string?> GetVersionAsync(string source, CancellationToken ct = default);

    /// <summary>Replaces everything stored for one document, in one step.</summary>
    Task ReplaceAsync(string source, string version, IReadOnlyList<Chunk> chunks, CancellationToken ct = default);

    /// <summary>Removes the documents that are not in the list.</summary>
    Task RemoveAllExceptAsync(IReadOnlyCollection<string> sources, CancellationToken ct = default);

    Task<IReadOnlyList<(Chunk Chunk, float Score)>> SearchAsync(ReadOnlyMemory<float> query, int k, CancellationToken ct = default);
}
