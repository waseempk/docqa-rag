using System.Security.Cryptography;
using System.Text;
using DocQa.Application.AI;
using Microsoft.Extensions.AI;

namespace DocQa.Application.Rag;

public class Ingestor(
    IEmbeddingGenerator<string, Embedding<float>> embedder,
    IVectorStore store,
    ChunkingOptions chunking,
    IAiModels models)
{
    public async Task IngestFolderAsync(string folder, CancellationToken ct = default)
    {
        var sources = new List<string>();
        var model = await models.EmbeddingModelAsync(ct);

        foreach (var file in Directory.GetFiles(folder, "*.txt"))
        {
            var source = Path.GetFileName(file);
            sources.Add(source);

            var text = await File.ReadAllTextAsync(file, ct);
            var version = Version(text, model);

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

    // Changes when the text, the chunking settings or the embedding model change.
    private string Version(string text, string model) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{chunking.Size}:{chunking.Overlap}:{model}:{text}")));
}
