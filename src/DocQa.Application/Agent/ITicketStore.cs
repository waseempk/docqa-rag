namespace DocQa.Application.Agent;

public record TicketDraft(string Id, string Summary, string Priority);

/// <summary>Where support tickets are kept. Implemented in Infrastructure.</summary>
public interface ITicketStore
{
    /// <summary>Stores a draft. It is not a ticket until a person approves it.</summary>
    Task<string> CreateDraftAsync(string summary, string priority, CancellationToken ct = default);

    Task<IReadOnlyList<TicketDraft>> DraftsAsync(CancellationToken ct = default);

    /// <summary>Turns a draft into a ticket. Returns the ticket id, or null if there is no such draft.</summary>
    Task<int?> ApproveAsync(string draftId, CancellationToken ct = default);
}