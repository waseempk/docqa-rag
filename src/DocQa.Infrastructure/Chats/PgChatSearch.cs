using DocQa.Application.Chats;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;

namespace DocQa.Infrastructure.Chats;

public class PgChatSearch(IDbContextFactory<DocQaDbContext> factory) : IChatSearch
{
    public async Task<IReadOnlyList<Passage>> SearchAsync(Guid chatId, ReadOnlyMemory<float> query, int k, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var vector = new Vector(query);

        var rows = await db.ChatChunks
            .Where(c => c.ChatId == chatId)   // filtered in the database, before ranking
            .Join(db.ChatDocuments, c => c.DocumentId, d => d.Id,
                (c, d) => new { d.FileName, c.Text, c.Page, Distance = c.Embedding.CosineDistance(vector) })
            .OrderBy(x => x.Distance)
            .Take(k)
            .ToListAsync(ct);

        return rows.Select(x => new Passage(x.FileName, x.Text, (float)(1 - x.Distance), x.Page)).ToList();
    }
}
