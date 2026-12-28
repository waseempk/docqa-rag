using System.Linq.Expressions;
using DocQa.Application.AI;
using DocQa.Application.Chats;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;

namespace DocQa.Infrastructure.Chats;

public class PgChatSearch(IDbContextFactory<DocQaDbContext> factory, IAiModels models) : IChatSearch
{
    private const int MaxFigures = 2;
    private const float MinFigureScore = 0.25f;   // an unrelated picture is worse than none
    private const int MaxOpenings = 5;

    private record Hit(Guid DocumentId, int Index, string FileName, string Text, int? Page, Guid? FigureId, double Distance);

    public async Task<IReadOnlyList<Passage>> SearchAsync(Guid chatId, ReadOnlyMemory<float> query, int k, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var vector = new Vector(query);
        var model = await models.EmbeddingModelAsync(ct);

        // Figures get their own places, or longer text passages would nearly always push them out.
        var text = await NearestAsync(c => c.FigureId == null, k);
        var figures = await NearestAsync(c => c.FigureId != null, MaxFigures);

        // The start of a document says who or what it is about. "The candidate's name" looks nothing like the name
        // at the top of a CV, so the search alone misses it.
        var missing = text.Select(h => h.DocumentId).Distinct()
            .Where(d => !text.Any(h => h.DocumentId == d && h.Index == 0)).Take(MaxOpenings).ToList();
        var openings = missing.Count == 0 ? []
            : await NearestAsync(c => c.Index == 0 && c.FigureId == null && missing.Contains(c.DocumentId), MaxOpenings);

        return text.Concat(openings).Concat(figures.Where(f => 1 - f.Distance >= MinFigureScore))
            .Select(h => new Passage(h.FileName, h.Text, (float)(1 - h.Distance), h.Page, h.FigureId)).ToList();

        Task<List<Hit>> NearestAsync(Expression<Func<LibraryChunkRow, bool>> which, int count) =>
            db.LibraryChunks
                .Where(c => db.ChatDocuments.Any(l => l.ChatId == chatId && l.DocumentId == c.DocumentId))   // filtered in the database, before ranking
                .Where(which)
                .Join(db.LibraryDocuments.Where(d => d.EmbeddingModel == model), c => c.DocumentId, d => d.Id,
                    (c, d) => new { c, d.FileName, Distance = c.Embedding.CosineDistance(vector) })
                .OrderBy(x => x.Distance)
                .Take(count)
                .Select(x => new Hit(x.c.DocumentId, x.c.Index, x.FileName, x.c.Text, x.c.Page, x.c.FigureId, x.Distance))
                .ToListAsync(ct);
    }
}
