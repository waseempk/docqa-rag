using DocQa.Application.Agent;

namespace DocQa.Infrastructure.Agent;

public class InMemoryTicketStore : ITicketStore
{
    private readonly object _lock = new();
    private readonly Dictionary<string, TicketDraft> _drafts = [];
    private readonly List<(int Id, string Summary, string Priority)> _tickets = [];

    public int Count
    {
        get { lock (_lock) return _tickets.Count; }
    }

    public string CreateDraft(string summary, string priority)
    {
        lock (_lock)
        {
            var id = Guid.NewGuid().ToString("N")[..8];
            _drafts[id] = new TicketDraft(id, summary, priority);
            return id;
        }
    }

    public IReadOnlyList<TicketDraft> Drafts()
    {
        lock (_lock) return _drafts.Values.ToList();
    }

    public int? Approve(string draftId)
    {
        lock (_lock)
        {
            if (!_drafts.Remove(draftId, out var draft))
                return null;

            var id = 5000 + _tickets.Count + 1;
            _tickets.Add((id, draft.Summary, draft.Priority));
            return id;
        }
    }
}