using DocQa.Api.Auth;
using DocQa.Api.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DocQa.Api.Controllers;

[ApiController]
[Route("api/admin/ai")]
[Authorize(Policy = Policies.Admin)]
public class AiSettingsController(AiAdministration ai, AuditLog audit) : ControllerBase
{
    [HttpGet]
    public Task<AiSettingsDto> Get(CancellationToken ct) => ai.GetAsync(ct);

    [HttpPut("connections/{name}")]
    public async Task<IActionResult> SaveConnection(string name, AiConnectionRequest request, CancellationToken ct)
    {
        if (ai.Provider(name) is not { } provider)
            return NotFound();
        if (await ai.SaveConnectionAsync(provider, request, ct) is { } reason)
            return Problem(reason, statusCode: 400);

        await audit.WriteAsync(User, provider.NeedsKey ? "changed the API key" : "changed the local AI server", provider.Name);
        return NoContent();
    }

    [HttpDelete("connections/{name}")]
    public async Task<IActionResult> RemoveConnection(string name, CancellationToken ct)
    {
        if (ai.Provider(name) is not { } provider)
            return NotFound();
        if (await ai.RemoveConnectionAsync(provider, ct) is { } reason)
            return Problem(reason, statusCode: 400);

        await audit.WriteAsync(User, provider.NeedsKey ? "removed the API key" : "removed the local AI server", provider.Name);
        return NoContent();
    }

    /// <summary>What the provider offers this account, with the list price where we know it.</summary>
    [HttpGet("connections/{name}/models")]
    public async Task<IActionResult> Models(string name, bool embeddings, CancellationToken ct)
    {
        if (ai.Provider(name) is not { } provider)
            return NotFound();
        var (reason, models) = await ai.ListModelsAsync(provider, embeddings, ct);
        return reason is null ? Ok(models) : Problem(reason, statusCode: 400);
    }

    [HttpPut("models")]
    public async Task<IActionResult> SaveModels(AiModelsRequest request, CancellationToken ct)
    {
        if (await ai.SaveModelsAsync(request, ct) is { } reason)
            return Problem(reason, statusCode: 400);

        await audit.WriteAsync(User, "set the AI models",
            $"answers: {request.Chat.Provider} {request.Chat.Model}, search: {request.Embeddings.Provider} {request.Embeddings.Model}");
        return NoContent();
    }
}
