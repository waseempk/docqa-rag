using DocQa.Application.Agent;
using DocQa.Application.Rag;
using DocQa.Tests.Fakes;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocQa.Tests.Application.Agent;

public class AgentServiceTests
{
    private static (AgentService Service, FakeChatClient Chat) Create()
    {
        var chat = new FakeChatClient("ok");
        var tools = new AgentTools(null!, new FakeTicketStore(), NullLogger<AgentTools>.Instance);
        var service = new AgentService(chat, tools, new RagOptions(), new FakeModels(), NullLogger<AgentService>.Instance);
        return (service, chat);
    }

    private static List<string> ToolNames(FakeChatClient chat) =>
        chat.LastOptions!.Tools!.Select(t => t.Name).ToList();

    [Fact]
    public async Task Customer_is_not_given_the_ticket_tool()
    {
        var (service, chat) = Create();

        await service.AskAsync("Please open a ticket", CallerRole.Customer, CancellationToken.None);

        Assert.DoesNotContain("CreateTicket", ToolNames(chat));
        Assert.Contains("GetOrderStatus", ToolNames(chat));
    }

    [Fact]
    public async Task Support_agent_is_given_the_ticket_tool()
    {
        var (service, chat) = Create();

        await service.AskAsync("Please open a ticket", CallerRole.SupportAgent, CancellationToken.None);

        Assert.Contains("CreateTicket", ToolNames(chat));
    }
}