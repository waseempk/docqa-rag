using DocQa.Api.Extensions;
using DocQa.Application.Rag;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.AI;

namespace DocQa.Api.Controllers;

[ApiController]
public class RagController(
    RagService rag,
    IEmbeddingGenerator<string, Embedding<float>> embedder,
    IVectorStore store) : ControllerBase
{
    // How were the documents cut up?
    [HttpGet("/debug/chunks")]
    public async Task<IActionResult> Chunks(CancellationToken ct) =>
        Ok((await store.GetAllAsync(ct)).Select(c => new { c.Source, c.Index, length = c.Text.Length, c.Text }));

    // What does retrieval return for a question? No chat model involved.
    [HttpGet("/debug/search")]
    public async Task<IActionResult> Search([FromQuery] string q, [FromQuery] int? k)
    {
        var queryVector = await embedder.GenerateVectorAsync(q);
        var hits = (await store.SearchAsync(queryVector, Math.Clamp(k ?? 4, 1, 20)))
            .Select(h => new { h.Score, h.Chunk.Source, h.Chunk.Index, h.Chunk.Text });
        return Ok(hits);
    }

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
