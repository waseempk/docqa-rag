using DocQa.Api.Contracts;
using DocQa.Api.Extensions;
using DocQa.Application.Rag;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.AI;

namespace DocQa.Api.Controllers;

[ApiController]
public class AiController(
    IChatClient chat,
    RagOptions options
    ) : ControllerBase
{
    
    // 1. Streams the answer back token by token as plain text.
    [HttpPost("/stream")]
    [EnableRateLimiting(RateLimitPolicies.Ask)]
    public async Task Stream([FromBody] ChatRequest req, CancellationToken ct)
    {
        Response.ContentType = "text/plain; charset=utf-8";

        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, "You are a helpful assistant. Keep answers short."),
            new(ChatRole.User, req.Message)
        };

        var limits = new ChatOptions { MaxOutputTokens = options.MaxOutputTokens };
        await foreach (var update in chat.GetStreamingResponseAsync(messages, limits, ct))
        {
            await Response.WriteAsync(update.Text, ct);
            await Response.Body.FlushAsync(ct);
        }
    }

    

}
