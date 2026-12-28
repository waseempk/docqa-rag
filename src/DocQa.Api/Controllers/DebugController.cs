using DocQa.Application.Rag;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.AI;

namespace DocQa.Api.Controllers;

/// <summary>Helpers for building the app. Outside Development they answer 404, as if they didn't exist.</summary>
[ApiController]
[DevelopmentOnly]
public class DebugController(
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
}

public sealed class DevelopmentOnlyAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        if (!context.HttpContext.RequestServices.GetRequiredService<IWebHostEnvironment>().IsDevelopment())
            context.Result = new NotFoundResult();
    }

    public void OnResourceExecuted(ResourceExecutedContext context) { }
}
