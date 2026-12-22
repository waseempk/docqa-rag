using DocQa.Application.Agent;
using Microsoft.Extensions.AI;

namespace DocQa.Tests.Application.Agent;

public class TraceBuilderTests
{
    [Fact]
    public void Lists_calls_and_results_in_order()
    {
        var messages = new List<ChatMessage>
        {
            new(ChatRole.User, "What is the status of order 1002?"),
            new(ChatRole.Assistant, [new FunctionCallContent("c1", "GetOrderStatus",
                new Dictionary<string, object?> { ["orderId"] = "1002" })]),
            new(ChatRole.Tool, [new FunctionResultContent("c1", "Processing")]),
            new(ChatRole.Assistant, "It is still processing.")
        };

        var trace = TraceBuilder.From(messages);

        Assert.Equal(2, trace.Count);
        Assert.Equal("CALL GetOrderStatus(orderId=1002)", trace[0]);
        Assert.Equal("RESULT Processing", trace[1]);
    }

    [Fact]
    public void Truncates_long_results()
    {
        var messages = new List<ChatMessage>
        {
            new(ChatRole.Tool, [new FunctionResultContent("c1", new string('x', 300))])
        };

        var trace = TraceBuilder.From(messages);

        Assert.Equal("RESULT " + new string('x', 200) + "...", trace[0]);
    }

    [Fact]
    public void Plain_conversation_has_an_empty_trace()
    {
        var messages = new List<ChatMessage>
        {
            new(ChatRole.User, "Hello"),
            new(ChatRole.Assistant, "Hi")
        };

        Assert.Empty(TraceBuilder.From(messages));
    }
}