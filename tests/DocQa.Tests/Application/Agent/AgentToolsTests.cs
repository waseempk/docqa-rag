using DocQa.Application.Agent;
using DocQa.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocQa.Tests.Application.Agent;

public class AgentToolsTests
{
    // The store and embedder are not used by the methods under test, so null is fine here.
    private static AgentTools Create(ITicketStore? tickets = null) =>
        new(null!, tickets ?? new FakeTicketStore(), NullLogger<AgentTools>.Instance);

    [Fact]
    public void Known_order_returns_its_status() =>
        Assert.Equal("Processing, expected to ship in 2 days", Create().GetOrderStatus("1002"));

    [Fact]
    public void Unknown_order_says_not_found() =>
        Assert.Equal("Order not found.", Create().GetOrderStatus("9999"));

    [Theory]
    [InlineData("abc")]
    [InlineData("12")]
    [InlineData("12345")]
    [InlineData("1002\n")]
    [InlineData("")]
    public void Malformed_order_numbers_are_rejected(string orderId) =>
        Assert.StartsWith("Invalid order number", Create().GetOrderStatus(orderId));

    [Fact]
    public async Task CreateTicket_makes_a_draft_not_a_ticket()
    {
        var tickets = new FakeTicketStore();

        var message = await Create(tickets).CreateTicket("Order 1002 is late", "HIGH");

        Assert.StartsWith("Draft ", message);
        Assert.Equal(0, tickets.Count);
        var draft = Assert.Single(await tickets.DraftsAsync());
        Assert.Equal("high", draft.Priority);
    }

    [Fact]
    public async Task CreateTicket_rejects_an_unknown_priority()
    {
        var tickets = new FakeTicketStore();

        var message = await Create(tickets).CreateTicket("Order 1002 is late", "urgent");

        Assert.StartsWith("Invalid priority", message);
        Assert.Empty(await tickets.DraftsAsync());
    }

    [Theory]
    [InlineData("")]
    [InlineData("hi")]
    public async Task CreateTicket_rejects_a_bad_summary(string summary)
    {
        var tickets = new FakeTicketStore();

        var message = await Create(tickets).CreateTicket(summary, "low");

        Assert.StartsWith("Invalid summary", message);
        Assert.Empty(await tickets.DraftsAsync());
    }
}