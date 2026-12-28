using DocQa.Application.AI;
using DocQa.Application.Rag;
using DocQa.Infrastructure.AI;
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
    IAiModels models,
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
                if (!await ProcessNextAsync(stop) && !await RefreshNextAsync(stop))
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
        await db.LibraryDocuments
            .Where(d => d.Status == DocumentStatus.Pending && d.Attempts >= MaxAttempts && d.LockedUntil < DateTimeOffset.UtcNow)
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.Status, DocumentStatus.Failed)
                .SetProperty(d => d.Error, "The file could not be processed."), ct);

        // The attempt is counted before the work starts, so a file that kills the worker isn't tried for ever.
        // SKIP LOCKED makes other workers pass over a row that is being taken right now.
        var document = (await db.LibraryDocuments.FromSql($"""
            UPDATE library_documents SET "Attempts" = "Attempts" + 1, "LockedUntil" = now() + interval '10 minutes'
            WHERE "Id" = (
                SELECT "Id" FROM library_documents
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
            if (e is AiNotConfiguredException)
            {
                // Nothing is wrong with the file. It waits until an admin has set up a provider.
                await db.LibraryDocuments.Where(d => d.Id == document.Id).ExecuteUpdateAsync(s => s
                    .SetProperty(d => d.Attempts, d => d.Attempts - 1)
                    .SetProperty(d => d.LockedUntil, DateTimeOffset.UtcNow.AddSeconds(15)), ct);
            }
            else if (badFile || document.Attempts >= MaxAttempts)
            {
                // Show our own messages, never internal error details.
                var reason = badFile ? e.Message : $"{AiErrors.Explain(e) ?? "The file could not be embedded."} Delete the file and upload it again.";
                await db.LibraryDocuments.Where(d => d.Id == document.Id).ExecuteUpdateAsync(s => s
                    .SetProperty(d => d.Status, DocumentStatus.Failed)
                    .SetProperty(d => d.Error, reason), ct);
            }
            else
            {
                var retryAt = DateTimeOffset.UtcNow.AddSeconds(30 * document.Attempts);
                await db.LibraryDocuments.Where(d => d.Id == document.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(d => d.LockedUntil, retryAt), ct);
            }
        }

        return true;
    }

    /// <summary>
    /// After a change of embedding model, makes new vectors from the stored text. The file isn't read again.
    /// The search skips a document until this is done, because vectors of two models can't be compared.
    /// </summary>
    public async Task<bool> RefreshNextAsync(CancellationToken ct)
    {
        var model = await models.EmbeddingModelAsync(ct);
        await using var db = await factory.CreateDbContextAsync(ct);
        var id = (await db.Database.SqlQuery<Guid>($"""
            UPDATE library_documents SET "LockedUntil" = now() + interval '10 minutes'
            WHERE "Id" = (
                SELECT "Id" FROM library_documents
                WHERE "Status" = {(int)DocumentStatus.Ready} AND "EmbeddingModel" IS DISTINCT FROM {model}
                  AND ("LockedUntil" IS NULL OR "LockedUntil" < now())
                ORDER BY "CreatedAt" LIMIT 1
                FOR UPDATE SKIP LOCKED)
            RETURNING "Id" AS "Value"
            """).ToListAsync(ct)).Cast<Guid?>().SingleOrDefault();
        if (id is null)
            return false;

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(ProcessingLimit);
        try
        {
            var chunks = await db.LibraryChunks.Where(c => c.DocumentId == id).OrderBy(c => c.Index).ToListAsync(limit.Token);
            foreach (var batch in chunks.Chunk(BatchSize))
            {
                var embeddings = await embedder.GenerateAsync(batch.Select(c => c.Text), cancellationToken: limit.Token);
                for (var i = 0; i < batch.Length; i++)
                    batch[i].Embedding = new Vector(embeddings[i].Vector);
            }
            await RequireSameModelAsync(model, limit.Token);

            await using var transaction = await db.Database.BeginTransactionAsync(limit.Token);
            await db.SaveChangesAsync(limit.Token);
            await db.LibraryDocuments.Where(d => d.Id == id).ExecuteUpdateAsync(s => s
                .SetProperty(d => d.EmbeddingModel, model)
                .SetProperty(d => d.LockedUntil, (DateTimeOffset?)null), limit.Token);
            await transaction.CommitAsync(limit.Token);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            log.LogWarning(e, "document {Id} could not be embedded with the new model, will retry", id);
            var retryAt = DateTimeOffset.UtcNow.AddSeconds(30);
            await db.LibraryDocuments.Where(d => d.Id == id).ExecuteUpdateAsync(s => s.SetProperty(d => d.LockedUntil, retryAt), ct);
        }
        return true;
    }

    // An admin may choose another model while a file is being embedded.
    private async Task RequireSameModelAsync(string model, CancellationToken ct)
    {
        if (await models.EmbeddingModelAsync(ct) != model)
            throw new InvalidOperationException("The embedding model changed during the work.");
    }

    private async Task EmbedAsync(DocQaDbContext db, LibraryDocumentRow document, CancellationToken ct)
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
            db.LibraryFigures.Add(new LibraryFigureRow
            {
                Id = id, DocumentId = document.Id, MediaType = figure.MediaType, Content = figure.Content
            });
            pieces.Add((figure.Page, "Figure: " + figure.Description, id));
        }

        var index = 0;
        var model = await models.EmbeddingModelAsync(ct);
        foreach (var batch in pieces.Chunk(BatchSize))
        {
            var embeddings = await embedder.GenerateAsync(batch.Select(p => p.Text), cancellationToken: ct);
            for (var i = 0; i < batch.Length; i++)
                db.LibraryChunks.Add(new LibraryChunkRow
                {
                    DocumentId = document.Id,
                    Index = index++,
                    Page = batch[i].Page,
                    FigureId = batch[i].FigureId,
                    Text = batch[i].Text,
                    Embedding = new Vector(embeddings[i].Vector)
                });
        }

        await RequireSameModelAsync(model, ct);

        document.ChunkCount = pieces.Count;
        document.EmbeddingModel = model;
        document.Status = DocumentStatus.Ready;
        document.LockedUntil = null;
        await db.SaveChangesAsync(ct);   // chunks and status are saved together
    }
}
