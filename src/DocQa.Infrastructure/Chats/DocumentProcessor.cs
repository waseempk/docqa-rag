using DocQa.Application.Chats;
using DocQa.Application.Rag;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Pgvector;

namespace DocQa.Infrastructure.Chats;

/// <summary>
/// Embeds uploaded documents in the background, so an upload returns at once.
/// The work list is the database itself (status Pending), so nothing is lost on a restart.
/// </summary>
public class DocumentProcessor(
    IDbContextFactory<DocQaDbContext> factory,
    ITextExtractor extractor,
    IEmbeddingGenerator<string, Embedding<float>> embedder,
    ChunkingOptions chunking,
    ILogger<DocumentProcessor> log) : BackgroundService
{
    private const int BatchSize = 100;

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                if (!await ProcessNextAsync(stop))
                    await Task.Delay(TimeSpan.FromSeconds(2), stop);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception e)   // for example the database is briefly unavailable
            {
                log.LogError(e, "document processing failed, will retry");
                await Task.Delay(TimeSpan.FromSeconds(10), stop);
            }
        }
    }

    private async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var document = await db.ChatDocuments
            .Where(d => d.Status == DocumentStatus.Pending)
            .OrderBy(d => d.CreatedAt)
            .FirstOrDefaultAsync(ct);
        if (document is null)
            return false;

        try
        {
            var text = extractor.Extract(document.FileName, document.Content);
            if (text.Length == 0)
                throw new InvalidDataException("No text found. Scanned images are not supported.");

            var pieces = Chunker.Split(text, chunking.Size, chunking.Overlap).ToList();
            var index = 0;
            foreach (var batch in pieces.Chunk(BatchSize))
            {
                var embeddings = await embedder.GenerateAsync(batch, cancellationToken: ct);
                for (var i = 0; i < batch.Length; i++)
                    db.ChatChunks.Add(new ChatChunkRow
                    {
                        ChatId = document.ChatId,
                        DocumentId = document.Id,
                        Index = index++,
                        Text = batch[i],
                        Embedding = new Vector(embeddings[i].Vector)
                    });
            }

            document.ChunkCount = pieces.Count;
            document.Status = DocumentStatus.Ready;
            await db.SaveChangesAsync(ct);   // chunks and status are saved together
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            log.LogWarning(e, "could not process document {Id}", document.Id);

            // Show our own messages, never internal error details.
            var reason = e is InvalidDataException ? e.Message : "The file could not be read or embedded.";
            await db.ChatDocuments.Where(d => d.Id == document.Id).ExecuteUpdateAsync(s => s
                .SetProperty(d => d.Status, DocumentStatus.Failed)
                .SetProperty(d => d.Error, reason), ct);
        }

        return true;
    }
}
