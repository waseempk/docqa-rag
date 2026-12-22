using DocQa.Api.Extensions;
using DocQa.Application.Agent;
using Microsoft.AspNetCore.Mvc;

namespace DocQa.Api.Controllers;

[ApiController]
public class TicketsController(ITicketStore tickets) : ControllerBase
{
    [HttpGet("/tickets/drafts")]
    public IActionResult Drafts() =>
        HttpContext.GetCallerRole() == CallerRole.SupportAgent
            ? Ok(tickets.Drafts())
            : StatusCode(StatusCodes.Status403Forbidden);

    [HttpPost("/tickets/drafts/{id}/approve")]
    public IActionResult Approve(string id)
    {
        if (HttpContext.GetCallerRole() != CallerRole.SupportAgent)
            return StatusCode(StatusCodes.Status403Forbidden);

        return tickets.Approve(id) is int ticketId
            ? Ok(new { ticketId })
            : NotFound();
    }
}