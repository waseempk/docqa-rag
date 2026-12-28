using DocQa.Api.Auth;
using DocQa.Api.Contracts;
using DocQa.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DocQa.Api.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(Policy = Policies.Admin)]
public class AdminController(DocQaDbContext db, ChatOwnership ownership, AuditLog audit) : ControllerBase
{
    [HttpGet("audit")]
    public async Task<IEnumerable<AuditDto>> Audit(CancellationToken ct) =>
        await db.AuditEntries.OrderByDescending(a => a.Id).Take(100)
            .Select(a => new AuditDto(a.At, a.Actor, a.Action, a.Target)).ToListAsync(ct);

    /// <summary>Chats nobody can manage, because the owner was disabled or may no longer create chats.</summary>
    [HttpGet("stranded-chats")]
    public async Task<IEnumerable<StrandedChatDto>> Stranded(CancellationToken ct) =>
        await StrandedChats()
            .OrderBy(c => c.Name)
            .Select(c => new StrandedChatDto(c.Id, c.Name,
                db.Users.Where(u => u.Id == c.OwnerId).Select(u => u.Email!).First(),
                c.Members.Where(m => m.UserId != c.OwnerId)
                    .Select(m => new MemberDto(m.UserId, m.User!.Email!, m.User.DisplayName, false,
                        m.User.IsActive && (m.User.CanCreateChats || m.User.IsAdmin))).ToList()))
            .ToListAsync(ct);

    [HttpPut("stranded-chats/{chatId:guid}/owner")]
    public async Task<IActionResult> SetOwner(Guid chatId, NewOwnerRequest request, CancellationToken ct)
    {
        // Only these. An admin can't take a chat away from an owner who still manages it.
        var name = await StrandedChats().Where(c => c.Id == chatId).Select(c => c.Name).SingleOrDefaultAsync(ct);
        if (name is null)
            return NotFound();
        if (await ownership.TransferAsync(chatId, request.UserId, ct) is { } reason)
            return Problem(reason, statusCode: 400);

        var owner = await db.Users.Where(u => u.Id == request.UserId).Select(u => u.Email).SingleAsync(ct);
        await audit.WriteAsync(User, $"gave the chat to {owner}", name);
        return NoContent();
    }

    private IQueryable<ChatRow> StrandedChats() => db.Chats.Where(c =>
        !db.Users.Any(u => u.Id == c.OwnerId && u.IsActive && (u.CanCreateChats || u.IsAdmin)));
}
