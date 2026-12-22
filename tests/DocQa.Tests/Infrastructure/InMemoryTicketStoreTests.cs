using DocQa.Infrastructure.Agent;

namespace DocQa.Tests.Infrastructure;

public class InMemoryTicketStoreTests
{
    [Fact]
    public void A_draft_is_not_a_ticket_until_it_is_approved()
    {
        var store = new InMemoryTicketStore();

        var draftId = store.CreateDraft("Order 1002 is late", "high");

        Assert.Equal(0, store.Count);
        Assert.Single(store.Drafts());

        Assert.NotNull(store.Approve(draftId));
        Assert.Equal(1, store.Count);
        Assert.Empty(store.Drafts());
    }

    [Fact]
    public void A_draft_can_only_be_approved_once()
    {
        var store = new InMemoryTicketStore();
        var draftId = store.CreateDraft("Order 1002 is late", "high");

        Assert.NotNull(store.Approve(draftId));
        Assert.Null(store.Approve(draftId));
        Assert.Equal(1, store.Count);
    }
}