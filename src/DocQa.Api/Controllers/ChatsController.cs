using DocQa.Api.Auth;
using DocQa.Api.Contracts;
using DocQa.Application.Chats;
using DocQa.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DocQa.Api.Controllers;

[ApiController]
[Route("api/chats")]
[Authorize]
public class ChatsController(DocQaDbContext db, UserManager<AppUser> users, ITextExtractor extractor) : ControllerBase
{
    private const long MaxFileBytes = 10 * 1024 * 1024;
    private const int MaxDocumentsPerChat = 50;

    private string UserId => users.GetUserId(User)!;
    private bool CanCreate => User.HasClaim(c => c.Type is Claims.CreateChats or Claims.Admin);

    [HttpGet]
    public async Task<IEnumerable<ChatSummary>> List(CancellationToken ct)
    {
        var me = UserId;
        return await db.Chats
            .Where(c => c.Members.Any(m => m.UserId == me))
            .OrderBy(c => c.Name)
            .Select(c => new ChatSummary(c.Id, c.Name, c.OwnerId == me))
            .ToListAsync(ct);
    }

    [HttpPost]
    public async Task<IActionResult> Create(ChatNameRequest request, CancellationToken ct)
    {
        if (!CanCreate)
            return Forbid();
        if (string.IsNullOrWhiteSpace(request.Name))
            return Problem("Give the chat a name.", statusCode: 400);

        var chat = new ChatRow
        {
            Id = Guid.NewGuid(),
            Name = request.Name.Trim(),
            OwnerId = UserId,
            CreatedAt = DateTimeOffset.UtcNow,
            Members = [new ChatMemberRow { UserId = UserId }]
        };
        db.Chats.Add(chat);
        await db.SaveChangesAsync(ct);
        return Ok(new ChatSummary(chat.Id, chat.Name, true));
    }

    [HttpGet("{chatId:guid}")]
    public async Task<IActionResult> Get(Guid chatId, CancellationToken ct)
    {
        var (chat, role) = await FindAsync(chatId, ct);
        if (chat is null)
            return NotFound();

        var documents = await db.ChatDocuments
            .Where(d => d.ChatId == chatId)
            .OrderBy(d => d.FileName)
            .Select(d => new { d.Id, d.FileName, d.Size, d.Status, d.Error, d.ChunkCount })   // not the file bytes
            .ToListAsync(ct);

        var manage = ChatAccess.CanManage(role, CanCreate);

        // Only the person managing the chat needs to see who else is in it.
        var members = manage
            ? await db.ChatMembers
                .Where(m => m.ChatId == chatId)
                .OrderBy(m => m.User!.DisplayName)
                .Select(m => new MemberDto(m.UserId, m.User!.Email!, m.User.DisplayName, m.UserId == chat.OwnerId))
                .ToListAsync(ct)
            : [];

        return Ok(new ChatDetails(chat.Id, chat.Name, manage,
            documents.Select(d => new DocumentDto(d.Id, d.FileName, d.Size, d.Status.ToString(), d.Error, d.ChunkCount)).ToList(),
            members));
    }

    [HttpDelete("{chatId:guid}")]
    public async Task<IActionResult> Delete(Guid chatId, CancellationToken ct)
    {
        if (await RequireManageAsync(chatId, ct) is { } denied)
            return denied;

        await db.Chats.Where(c => c.Id == chatId).ExecuteDeleteAsync(ct);   // cascades to everything in it
        return NoContent();
    }

    [HttpPost("{chatId:guid}/members")]
    public async Task<IActionResult> AddMember(Guid chatId, AddMemberRequest request, CancellationToken ct)
    {
        if (await RequireManageAsync(chatId, ct) is { } denied)
            return denied;

        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null || !user.IsActive)
            return Problem("There is no active user with that email. An admin creates users.", statusCode: 400);

        if (!await db.ChatMembers.AnyAsync(m => m.ChatId == chatId && m.UserId == user.Id, ct))
        {
            db.ChatMembers.Add(new ChatMemberRow { ChatId = chatId, UserId = user.Id });
            await db.SaveChangesAsync(ct);
        }
        return NoContent();
    }

    [HttpDelete("{chatId:guid}/members/{userId}")]
    public async Task<IActionResult> RemoveMember(Guid chatId, string userId, CancellationToken ct)
    {
        if (await RequireManageAsync(chatId, ct) is { } denied)
            return denied;
        if (userId == UserId)
            return Problem("The owner can't be removed.", statusCode: 400);

        await db.ChatMembers.Where(m => m.ChatId == chatId && m.UserId == userId).ExecuteDeleteAsync(ct);
        return NoContent();
    }

    [HttpPost("{chatId:guid}/documents")]
    [RequestSizeLimit(MaxFileBytes + 64 * 1024)]
    public async Task<IActionResult> Upload(Guid chatId, IFormFile file, CancellationToken ct)
    {
        if (await RequireManageAsync(chatId, ct) is { } denied)
            return denied;

        var name = Path.GetFileName(file.FileName).Trim();
        if (name.Length is 0 or > 200)
            return Problem("The file name must be 1 to 200 characters.", statusCode: 400);
        if (!extractor.Supports(name))
            return Problem("Upload a PDF, DOCX, TXT or MD file.", statusCode: 400);
        if (file.Length is 0 or > MaxFileBytes)
            return Problem("The file must not be empty or larger than 10 MB.", statusCode: 400);
        if (await db.ChatDocuments.CountAsync(d => d.ChatId == chatId, ct) >= MaxDocumentsPerChat)
            return Problem($"A chat can hold {MaxDocumentsPerChat} documents.", statusCode: 400);
        if (await db.ChatDocuments.AnyAsync(d => d.ChatId == chatId && d.FileName == name, ct))
            return Problem("This chat already has a file with that name. Delete it first.", statusCode: 409);

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        db.ChatDocuments.Add(new ChatDocumentRow
        {
            Id = Guid.NewGuid(),
            ChatId = chatId,
            FileName = name,
            Size = file.Length,
            Content = buffer.ToArray(),
            Status = DocumentStatus.Pending,
            CreatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync(ct);
        return Accepted();
    }

    [HttpDelete("{chatId:guid}/documents/{documentId:guid}")]
    public async Task<IActionResult> DeleteDocument(Guid chatId, Guid documentId, CancellationToken ct)
    {
        if (await RequireManageAsync(chatId, ct) is { } denied)
            return denied;

        // Both ids, so a document of another chat can't be deleted through this one.
        var deleted = await db.ChatDocuments.Where(d => d.ChatId == chatId && d.Id == documentId).ExecuteDeleteAsync(ct);
        return deleted == 0 ? NotFound() : NoContent();
    }

    private async Task<(ChatRow? Chat, ChatRole Role)> FindAsync(Guid chatId, CancellationToken ct)
    {
        var me = UserId;
        var found = await db.Chats.AsNoTracking()
            .Where(c => c.Id == chatId)
            .Select(c => new { Chat = c, IsMember = c.Members.Any(m => m.UserId == me) })
            .SingleOrDefaultAsync(ct);

        var role = found is null ? ChatRole.None : ChatAccess.RoleOf(me, found.Chat.OwnerId, found.IsMember);
        return ChatAccess.CanView(role) ? (found!.Chat, role) : (null, role);
    }

    // Not a member: 404, so the chat's existence isn't revealed. Member without rights: 403.
    private async Task<IActionResult?> RequireManageAsync(Guid chatId, CancellationToken ct)
    {
        var (chat, role) = await FindAsync(chatId, ct);
        if (chat is null)
            return NotFound();
        return ChatAccess.CanManage(role, CanCreate) ? null : Forbid();
    }
}
