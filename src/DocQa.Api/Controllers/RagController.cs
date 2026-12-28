using DocQa.Api.Extensions;
using DocQa.Application.Rag;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DocQa.Api.Controllers;

[ApiController]
public class RagController(RagService rag) : ControllerBase
{
    // Answers a question using only the retrieved chunks (the full RAG flow).
    [HttpGet("/ask")]
    [EnableRateLimiting(RateLimitPolicies.Ask)]
    public async Task<IActionResult> Ask([FromQuery] string q, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Length > 1000)
            return BadRequest("Question must be 1-1000 characters.");

        return Ok(await rag.AskAsync(q, ct));
    }
}
