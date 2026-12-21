using Microsoft.Extensions.AI;

namespace DocQa.Application.Rag;

public class Ingestor(
    IEmbeddingGenerator<string, Embedding<float>> embedder,
    IVectorStore store,
    ChunkingOptions chunking)
{
    public async Task IngestFolderAsync(string folder)
    {
        foreach (var file in Directory.GetFiles(folder, "*.txt"))
        {
            var text = await File.ReadAllTextAsync(file);
            var pieces = Chunker.Split(text, chunking.Size, chunking.Overlap).ToList();
            var embeddings = await embedder.GenerateAsync(pieces);   // one call for all chunks of this file

            for (int i = 0; i < pieces.Count; i++)
                store.Add(new Chunk(Path.GetFileName(file), i, pieces[i], embeddings[i].Vector));
        }
    }
}
