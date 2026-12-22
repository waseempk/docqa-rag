using DocQa.Api.Extensions;
using DocQa.Application.Agent;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DocQa.Api.Controllers;

[ApiController]
public class AgentController(AgentService agent) : ControllerBase
{
    // The model decides which tools to call, from the set this caller's role allows.
    [HttpGet("/agent")]
    [EnableRateLimiting(RateLimitPolicies.Ask)]
    public async Task<IActionResult> Ask([FromQuery] string q, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Length > 1000)
            return BadRequest("Question must be 1-1000 characters.");

        return Ok(await agent.AskAsync(q, HttpContext.GetCallerRole(), ct));
    }
}