using DocQa.Application.Rag;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;

namespace DocQa.Infrastructure.Rag;

/// <summary>Chunks in PostgreSQL. The database compares the vectors, using the pgvector extension.</summary>
public class PgVectorStore(IDbContextFactory<DocQaDbContext> factory) : IVectorStore
{
    public async Task<IReadOnlyList<Chunk>> GetAllAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var rows = await db.Chunks.AsNoTracking().OrderBy(c => c.Source).ThenBy(c => c.Index).ToListAsync(ct);
        return rows.Select(ToChunk).ToList();
    }

    public async Task<string?> GetVersionAsync(string source, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Documents.Where(d => d.Source == source).Select(d => d.Version).SingleOrDefaultAsync(ct);
    }

    public async Task ReplaceAsync(string source, string version, IReadOnlyList<Chunk> chunks, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        await db.Documents.Where(d => d.Source == source).ExecuteDeleteAsync(ct);   // cascades to its chunks
        db.Documents.Add(new DocumentRow
        {
            Source = source,
            Version = version,
            Chunks = chunks.Select(c => new ChunkRow
            {
                Source = source,
                Index = c.Index,
                Text = c.Text,
                Embedding = new Vector(c.Vector)
            }).ToList()
        });

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    public async Task RemoveAllExceptAsync(IReadOnlyCollection<string> sources, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        await db.Documents.Where(d => !sources.Contains(d.Source)).ExecuteDeleteAsync(ct);
    }

    public async Task<IReadOnlyList<(Chunk Chunk, float Score)>> SearchAsync(
        ReadOnlyMemory<float> query, int k, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var vector = new Vector(query);

        var rows = await db.Chunks.AsNoTracking()
            .Select(c => new { Row = c, Distance = c.Embedding.CosineDistance(vector) })
            .OrderBy(x => x.Distance)
            .Take(k)
            .ToListAsync(ct);

        // pgvector returns a distance (0 is identical). The rest of the app expects similarity (1 is identical).
        return rows.Select(x => (ToChunk(x.Row), (float)(1 - x.Distance))).ToList();
    }

    private static Chunk ToChunk(ChunkRow row) => new(row.Source, row.Index, row.Text, row.Embedding.ToArray());
}
