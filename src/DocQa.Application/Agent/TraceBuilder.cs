using Microsoft.Extensions.AI;

namespace DocQa.Application.Agent;

/// <summary>Turns the messages of an agent run into a readable list of tool calls and results.</summary>
public static class TraceBuilder
{
    private const int MaxResultLength = 200;

    public static List<string> From(IEnumerable<ChatMessage> messages)
    {
        var trace = new List<string>();

        foreach (var content in messages.SelectMany(m => m.Contents))
        {
            if (content is FunctionCallContent call)
            {
                var args = call.Arguments is null
                    ? ""
                    : string.Join(", ", call.Arguments.Select(a => $"{a.Key}={a.Value}"));
                trace.Add($"CALL {call.Name}({args})");
            }
            else if (content is FunctionResultContent result)
            {
                var text = result.Result?.ToString() ?? "";
                trace.Add($"RESULT {(text.Length > MaxResultLength ? text[..MaxResultLength] + "..." : text)}");
            }
        }

        return trace;
    }
}