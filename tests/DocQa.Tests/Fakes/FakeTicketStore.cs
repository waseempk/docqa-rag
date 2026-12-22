using DocQa.Application.Agent;

namespace DocQa.Tests.Fakes;

public sealed class FakeTicketStore : ITicketStore
{
    private readonly List<TicketDraft> _drafts = [];
    private int _approved;

    public int Count => _approved;

    public string CreateDraft(string summary, string priority)
    {
        var id = $"d{_drafts.Count + 1}";
        _drafts.Add(new TicketDraft(id, summary, priority));
        return id;
    }

    public IReadOnlyList<TicketDraft> Drafts() => _drafts.ToList();

    public int? Approve(string draftId)
    {
        var draft = _drafts.FirstOrDefault(d => d.Id == draftId);
        if (draft is null) return null;

        _drafts.Remove(draft);
        return 5000 + ++_approved;
    }
}