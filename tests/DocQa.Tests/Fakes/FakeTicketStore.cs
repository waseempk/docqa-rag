using DocQa.Application.Agent;

namespace DocQa.Tests.Fakes;

public sealed class FakeTicketStore : ITicketStore
{
    private readonly List<TicketDraft> _drafts = [];
    private int _approved;

    public int Count => _approved;

    public Task<string> CreateDraftAsync(string summary, string priority, CancellationToken ct = default)
    {
        var id = $"d{_drafts.Count + 1}";
        _drafts.Add(new TicketDraft(id, summary, priority));
        return Task.FromResult(id);
    }

    public Task<IReadOnlyList<TicketDraft>> DraftsAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<TicketDraft>>(_drafts.ToList());

    public Task<int?> ApproveAsync(string draftId, CancellationToken ct = default)
    {
        var draft = _drafts.FirstOrDefault(d => d.Id == draftId);
        if (draft is null) return Task.FromResult<int?>(null);

        _drafts.Remove(draft);
        return Task.FromResult<int?>(5000 + ++_approved);
    }
}