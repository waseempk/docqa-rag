using DocQa.Application.Rag;
using DocQa.Tests.Fakes;

namespace DocQa.Tests.Application.Rag;

public sealed class IngestorTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory().FullName;
    private readonly FakeVectorStore _store = new();
    private readonly FakeEmbedder _embedder = new();

    private Ingestor Create() => new(_embedder, _store, new ChunkingOptions { Size = 600, Overlap = 100 }, new FakeModels());

    private void Write(string name, string text) => File.WriteAllText(Path.Combine(_folder, name), text);

    [Fact]
    public async Task Unchanged_documents_are_not_embedded_again()
    {
        Write("a.txt", "Returns are accepted for 30 days.");

        await Create().IngestFolderAsync(_folder);
        await Create().IngestFolderAsync(_folder);

        Assert.Equal(1, _embedder.Calls);
    }

    [Fact]
    public async Task Changed_documents_are_embedded_again()
    {
        Write("a.txt", "Returns are accepted for 30 days.");
        await Create().IngestFolderAsync(_folder);

        Write("a.txt", "Returns are accepted for 60 days.");
        await Create().IngestFolderAsync(_folder);

        Assert.Equal(2, _embedder.Calls);
    }

    [Fact]
    public async Task Deleted_documents_are_removed()
    {
        Write("a.txt", "Returns are accepted for 30 days.");
        await Create().IngestFolderAsync(_folder);

        File.Delete(Path.Combine(_folder, "a.txt"));
        await Create().IngestFolderAsync(_folder);

        Assert.Empty(_store.Versions);
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
