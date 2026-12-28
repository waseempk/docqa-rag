using DocQa.Application.Rag;

namespace DocQa.Tests.Fakes;

public sealed class FakeVectorStore : IVectorStore
{
    public Dictionary<string, string> Versions { get; } = [];

    public Task<string?> GetVersionAsync(string source, CancellationToken ct = default) =>
        Task.FromResult(Versions.GetValueOrDefault(source));

    public Task ReplaceAsync(string source, string version, IReadOnlyList<Chunk> chunks, CancellationToken ct = default)
    {
        Versions[source] = version;
        return Task.CompletedTask;
    }

    public Task RemoveAllExceptAsync(IReadOnlyCollection<string> sources, CancellationToken ct = default)
    {
        foreach (var source in Versions.Keys.Except(sources).ToList())
            Versions.Remove(source);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Chunk>> GetAllAsync(CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<(Chunk Chunk, float Score)>> SearchAsync(
        ReadOnlyMemory<float> query, int k, CancellationToken ct = default) =>
        throw new NotSupportedException();
}
