using DocQa.Application.Agent;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DocQa.Infrastructure.Agent;

public class PgTicketStore(IDbContextFactory<DocQaDbContext> factory) : ITicketStore
{
    public async Task<string> CreateDraftAsync(string summary, string priority, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var row = new TicketRow
        {
            DraftId = Guid.NewGuid().ToString("N")[..12],
            Summary = summary,
            Priority = priority,
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.Tickets.Add(row);
        await db.SaveChangesAsync(ct);
        return row.DraftId;
    }

    public async Task<IReadOnlyList<TicketDraft>> DraftsAsync(CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.Tickets.Where(t => t.ApprovedAt == null).OrderBy(t => t.Id)
            .Select(t => new TicketDraft(t.DraftId, t.Summary, t.Priority)).ToListAsync(ct);
    }

    public async Task<int?> ApproveAsync(string draftId, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);

        // One statement, so two people approving at the same moment can't both succeed.
        var approved = await db.Tickets.Where(t => t.DraftId == draftId && t.ApprovedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ApprovedAt, DateTimeOffset.UtcNow), ct);

        return approved == 0 ? null : await db.Tickets.Where(t => t.DraftId == draftId).Select(t => t.Id).SingleAsync(ct);
    }
}
