using DocQa;
using DocQa.Api.Contracts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.AI;
using System.Numerics.Tensors;

namespace AiLab.Controllers;

[ApiController]
public class AiController(
    IChatClient chat
    ) : ControllerBase
{
    
    // 1. Streams the answer back token by token as plain text.
    [HttpPost("/stream")]
    public async Task Stream([FromBody] ChatRequest req, CancellationToken ct)
    {
        Response.ContentType = "text/plain; charset=utf-8";

        var messages = new List<ChatMessage>
        {
            new(ChatRole.System, "You are a helpful assistant. Keep answers short."),
            new(ChatRole.User, req.Message)
        };

        await foreach (var update in chat.GetStreamingResponseAsync(messages, cancellationToken: ct))
        {
            await Response.WriteAsync(update.Text, ct);
            await Response.Body.FlushAsync(ct);
        }
    }

    [HttpGet("/tools")]
    public async Task<ActionResult<string>> Tools(string q, IChatClient chat)
    {
        var options = new ChatOptions
        {
            Temperature = 0f,
            Tools =
            [
                AIFunctionFactory.Create(ClinicTools.GetClinicHours),
                AIFunctionFactory.Create(ClinicTools.GetClinicPhone)
            ]
        };

        var response = await chat.GetResponseAsync(q, options);
        return response.Text;
    }

}
