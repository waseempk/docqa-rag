using DocQa.Application.Chats;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;

namespace DocQa.Infrastructure.Chats;

public class PgChatSearch(IDbContextFactory<DocQaDbContext> factory) : IChatSearch
{
    private const int MaxFigures = 2;
    private const float MinFigureScore = 0.25f;   // an unrelated picture is worse than none

    public async Task<IReadOnlyList<Passage>> SearchAsync(Guid chatId, ReadOnlyMemory<float> query, int k, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var vector = new Vector(query);

        // Figures get their own places, or longer text passages would nearly always push them out.
        var text = await NearestAsync(db.ChatChunks.Where(c => c.FigureId == null), k);
        var figures = await NearestAsync(db.ChatChunks.Where(c => c.FigureId != null), MaxFigures);
        return [.. text, .. figures.Where(f => f.Score >= MinFigureScore)];

        async Task<List<Passage>> NearestAsync(IQueryable<ChatChunkRow> chunks, int count)
        {
            var rows = await chunks
                .Where(c => c.ChatId == chatId)   // filtered in the database, before ranking
                .Join(db.ChatDocuments, c => c.DocumentId, d => d.Id,
                    (c, d) => new { d.FileName, c.Text, c.Page, c.FigureId, Distance = c.Embedding.CosineDistance(vector) })
                .OrderBy(x => x.Distance)
                .Take(count)
                .ToListAsync(ct);

            return rows.Select(x => new Passage(x.FileName, x.Text, (float)(1 - x.Distance), x.Page, x.FigureId)).ToList();
        }
    }
}
