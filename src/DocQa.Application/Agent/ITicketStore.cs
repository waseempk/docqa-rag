namespace DocQa.Application.Agent;

public record TicketDraft(string Id, string Summary, string Priority);

/// <summary>Where support tickets are kept. Implemented in Infrastructure.</summary>
public interface ITicketStore
{
    /// <summary>Approved tickets only. Drafts don't count.</summary>
    int Count { get; }

    /// <summary>Stores a draft. It is not a ticket until a person approves it.</summary>
    string CreateDraft(string summary, string priority);

    IReadOnlyList<TicketDraft> Drafts();

    /// <summary>Turns a draft into a ticket. Returns the ticket id, or null if there is no such draft.</summary>
    int? Approve(string draftId);
}