using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.AI;

namespace DocQa.Application.Rag;

public class Ingestor(
    IEmbeddingGenerator<string, Embedding<float>> embedder,
    IVectorStore store,
    ChunkingOptions chunking)
{
    public async Task IngestFolderAsync(string folder, CancellationToken ct = default)
    {
        var sources = new List<string>();

        foreach (var file in Directory.GetFiles(folder, "*.txt"))
        {
            var source = Path.GetFileName(file);
            sources.Add(source);

            var text = await File.ReadAllTextAsync(file, ct);
            var version = Version(text);

            // Embedding costs money, so skip documents that haven't changed since the last start.
            if (await store.GetVersionAsync(source, ct) == version)
                continue;

            var pieces = Chunker.Split(text, chunking.Size, chunking.Overlap).ToList();
            var embeddings = await embedder.GenerateAsync(pieces, cancellationToken: ct);   // one call per file

            var chunks = pieces.Select((piece, i) => new Chunk(source, i, piece, embeddings[i].Vector)).ToList();
            await store.ReplaceAsync(source, version, chunks, ct);
        }

        await store.RemoveAllExceptAsync(sources, ct);
    }

    // Changes when the text or the chunking settings change.
    private string Version(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{chunking.Size}:{chunking.Overlap}:{text}")));
}
