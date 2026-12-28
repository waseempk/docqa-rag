using DocQa.Application.Rag;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Pgvector;

namespace DocQa.Worker;

/// <summary>
/// Embeds uploaded documents. The queue is the database itself (status Pending), so nothing is lost on a restart.
/// Several workers can run at once: each takes a document by locking it for a while.
/// </summary>
public class DocumentProcessor(
    IDbContextFactory<DocQaDbContext> factory,
    IsolatedExtractor extractor,
    FigureDescriber describer,
    IEmbeddingGenerator<string, Embedding<float>> embedder,
    ChunkingOptions chunking,
    ILogger<DocumentProcessor> log) : BackgroundService
{
    public const int MaxAttempts = 3;
    private const int BatchSize = 100;

    // Shorter than the 10-minute lock below, so two workers never write the same document.
    private static readonly TimeSpan ProcessingLimit = TimeSpan.FromMinutes(8);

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

    public async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);

        // A worker that died on its last attempt can't report it, so do it here.
        await db.ChatDocuments
            .Where(d => d.Status == DocumentStatus.Pending && d.Attempts >= MaxAttempts && d.LockedUntil < DateTimeOffset.UtcNow)
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.Status, DocumentStatus.Failed)
                .SetProperty(d => d.Error, "The file could not be processed."), ct);

        // The attempt is counted before the work starts, so a file that kills the worker isn't tried for ever.
        // SKIP LOCKED makes other workers pass over a row that is being taken right now.
        var document = (await db.ChatDocuments.FromSql($"""
            UPDATE chat_documents SET "Attempts" = "Attempts" + 1, "LockedUntil" = now() + interval '10 minutes'
            WHERE "Id" = (
                SELECT "Id" FROM chat_documents
                WHERE "Status" = {(int)DocumentStatus.Pending} AND "Attempts" < {MaxAttempts}
                  AND ("LockedUntil" IS NULL OR "LockedUntil" < now())
                ORDER BY "CreatedAt" LIMIT 1
                FOR UPDATE SKIP LOCKED)
            RETURNING *
            """).ToListAsync(ct)).SingleOrDefault();
        if (document is null)
            return false;

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(ProcessingLimit);
        try
        {
            await EmbedAsync(db, document, limit.Token);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            log.LogWarning(e, "document {Id} failed on attempt {Attempt}", document.Id, document.Attempts);

            // A bad file stays bad. Anything else, such as the AI service being down, may pass, so wait and try again.
            var badFile = e is InvalidDataException;
            if (badFile || document.Attempts >= MaxAttempts)
            {
                // Show our own messages, never internal error details.
                var reason = badFile ? e.Message : "The file could not be embedded. Delete it and upload it again.";
                await db.ChatDocuments.Where(d => d.Id == document.Id).ExecuteUpdateAsync(s => s
                    .SetProperty(d => d.Status, DocumentStatus.Failed)
                    .SetProperty(d => d.Error, reason), ct);
            }
            else
            {
                var retryAt = DateTimeOffset.UtcNow.AddSeconds(30 * document.Attempts);
                await db.ChatDocuments.Where(d => d.Id == document.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.LockedUntil, retryAt), ct);
            }
        }

        return true;
    }

    private async Task EmbedAsync(DocQaDbContext db, ChatDocumentRow document, CancellationToken ct)
    {
        var (pages, found) = await extractor.ExtractAsync(document.FileName, document.Content, ct);
        if (pages.Count == 0)
            throw new InvalidDataException("No text found. Scanned images are not supported.");

        // Each page is split on its own, so every chunk has exactly one page number.
        var pieces = pages
            .SelectMany(p => Chunker.Split(p.Text, chunking.Size, chunking.Overlap).Select(t => (p.Page, Text: t, FigureId: (Guid?)null)))
            .ToList();

        // A figure is searched by its description, and shown when an answer cites it.
        foreach (var figure in await describer.DescribeAsync(found, ct))
        {
            var id = Guid.NewGuid();
            db.ChatFigures.Add(new ChatFigureRow
            {
                Id = id, ChatId = document.ChatId, DocumentId = document.Id, MediaType = figure.MediaType, Content = figure.Content
            });
            pieces.Add((figure.Page, "Figure: " + figure.Description, id));
        }

        var index = 0;
        foreach (var batch in pieces.Chunk(BatchSize))
        {
            var embeddings = await embedder.GenerateAsync(batch.Select(p => p.Text), cancellationToken: ct);
            for (var i = 0; i < batch.Length; i++)
                db.ChatChunks.Add(new ChatChunkRow
                {
                    ChatId = document.ChatId,
                    DocumentId = document.Id,
                    Index = index++,
                    Page = batch[i].Page,
                    FigureId = batch[i].FigureId,
                    Text = batch[i].Text,
                    Embedding = new Vector(embeddings[i].Vector)
                });
        }

        document.ChunkCount = pieces.Count;
        document.Status = DocumentStatus.Ready;
        document.LockedUntil = null;
        await db.SaveChangesAsync(ct);   // chunks and status are saved together
    }
}
