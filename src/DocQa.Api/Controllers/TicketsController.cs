using DocQa.Api.Extensions;
using DocQa.Application.Agent;
using Microsoft.AspNetCore.Mvc;

namespace DocQa.Api.Controllers;

[ApiController]
public class TicketsController(ITicketStore tickets) : ControllerBase
{
    [HttpGet("/tickets/drafts")]
    public async Task<IActionResult> Drafts(CancellationToken ct) =>
        HttpContext.GetCallerRole() == CallerRole.SupportAgent
            ? Ok(await tickets.DraftsAsync(ct))
            : StatusCode(StatusCodes.Status403Forbidden);

    [HttpPost("/tickets/drafts/{id}/approve")]
    public async Task<IActionResult> Approve(string id, CancellationToken ct)
    {
        if (HttpContext.GetCallerRole() != CallerRole.SupportAgent)
            return StatusCode(StatusCodes.Status403Forbidden);

        return await tickets.ApproveAsync(id, ct) is int ticketId
            ? Ok(new { ticketId })
            : NotFound();
    }
}