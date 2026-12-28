using DocQa.Api.Auth;
using DocQa.Api.Contracts;
using DocQa.Application.Chats;
using DocQa.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace DocQa.Api.Controllers;

[ApiController]
[Route("api/chats")]
[Authorize]
public class ChatsController(DocQaDbContext db, UserManager<AppUser> users, ChatAnswerer answerer, ConversationNamer namer,
    Limits limits, ChatOwnership ownership, ILogger<ChatsController> log) : ControllerBase
{
    private const long MaxFileBytes = 10 * 1024 * 1024;
    private const int MaxDocumentsPerChat = 50;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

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
        if (await limits.CheckOwnerAsync(UserId, moreChats: 1, moreBytes: 0, ct) is { } reason)
            return Problem(reason, statusCode: 400);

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
            .Select(d => new { d.Id, d.FileName, d.Size, d.Status, d.Error, Figures = db.ChatFigures.Count(f => f.DocumentId == d.Id) })   // not the file bytes
            .ToListAsync(ct);

        var manage = ChatAccess.CanManage(role, CanCreate);

        // Only the person managing the chat needs to see who else is in it.
        var members = manage
            ? await db.ChatMembers
                .Where(m => m.ChatId == chatId)
                .OrderBy(m => m.User!.DisplayName)
                .Select(m => new MemberDto(m.UserId, m.User!.Email!, m.User.DisplayName, m.UserId == chat.OwnerId,
                    m.User.IsActive && (m.User.CanCreateChats || m.User.IsAdmin)))
                .ToListAsync(ct)
            : [];

        return Ok(new ChatDetails(chat.Id, chat.Name, manage,
            documents.Select(d => new DocumentDto(d.Id, d.FileName, d.Size, d.Status.ToString(), d.Error, d.Figures)).ToList(),
            members));
    }

    [HttpPut("{chatId:guid}")]
    public async Task<IActionResult> Rename(Guid chatId, ChatNameRequest request, CancellationToken ct)
    {
        if (await RequireManageAsync(chatId, ct) is { } denied)
            return denied;

        var name = request.Name.Trim();
        if (name.Length == 0)
            return Problem("Give the chat a name.", statusCode: 400);

        await db.Chats.Where(c => c.Id == chatId).ExecuteUpdateAsync(s => s.SetProperty(c => c.Name, name), ct);
        return NoContent();
    }

    [HttpPut("{chatId:guid}/owner")]
    public async Task<IActionResult> SetOwner(Guid chatId, NewOwnerRequest request, CancellationToken ct)
    {
        if (await RequireManageAsync(chatId, ct) is { } denied)
            return denied;

        return await ownership.TransferAsync(chatId, request.UserId, ct) is { } reason
            ? Problem(reason, statusCode: 400)
            : NoContent();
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
        if (!SupportedFiles.Contains(name))
            return Problem("Upload a PDF, DOCX, TXT or MD file.", statusCode: 400);
        if (file.Length is 0 or > MaxFileBytes)
            return Problem("The file must not be empty or larger than 10 MB.", statusCode: 400);
        if (await db.ChatDocuments.CountAsync(d => d.ChatId == chatId, ct) >= MaxDocumentsPerChat)
            return Problem($"A chat can hold {MaxDocumentsPerChat} documents.", statusCode: 400);
        if (await db.ChatDocuments.AnyAsync(d => d.ChatId == chatId && d.FileName == name, ct))
            return Problem("This chat already has a file with that name. Delete it first.", statusCode: 409);

        if (await limits.CheckOwnerAsync(UserId, moreChats: 0, moreBytes: file.Length, ct) is { } reason)
            return Problem(reason, statusCode: 400);
        if (!await limits.TryUseUploadAsync(UserId, ct))
            return Problem("You have reached today's upload limit. Try again tomorrow.", statusCode: 429);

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

    [HttpGet("{chatId:guid}/figures/{figureId:guid}")]
    public async Task<IActionResult> Figure(Guid chatId, Guid figureId, CancellationToken ct)
    {
        if ((await FindAsync(chatId, ct)).Chat is null)
            return NotFound();

        // Both ids, so a figure of another chat can't be read through this one.
        var figure = await db.ChatFigures.SingleOrDefaultAsync(f => f.ChatId == chatId && f.Id == figureId, ct);
        if (figure is null)
            return NotFound();

        Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";   // a picture, never a page
        return File(figure.Content, figure.MediaType);
    }

    [HttpGet("{chatId:guid}/conversations")]
    public async Task<IActionResult> Conversations(Guid chatId, CancellationToken ct)
    {
        if ((await FindAsync(chatId, ct)).Chat is null)
            return NotFound();

        return Ok(await Mine(chatId).OrderByDescending(c => c.UpdatedAt)
            .Select(c => new ConversationDto(c.Id, c.Name)).ToListAsync(ct));
    }

    [HttpGet("{chatId:guid}/conversations/{id:guid}/messages")]
    public async Task<IActionResult> Messages(Guid chatId, Guid id, CancellationToken ct)
    {
        if ((await FindAsync(chatId, ct)).Chat is null || !await Mine(chatId).AnyAsync(c => c.Id == id, ct))
            return NotFound();

        var rows = await db.ChatMessages.Where(m => m.ConversationId == id).OrderBy(m => m.Id).ToListAsync(ct);
        return Ok(rows.Select(m => new MessageDto(m.FromUser, m.Text,
            m.CitationsJson is null ? [] : JsonSerializer.Deserialize<List<Citation>>(m.CitationsJson, Json)!)));
    }

    [HttpPut("{chatId:guid}/conversations/{id:guid}")]
    public async Task<IActionResult> RenameConversation(Guid chatId, Guid id, ChatNameRequest request, CancellationToken ct)
    {
        if ((await FindAsync(chatId, ct)).Chat is null)
            return NotFound();

        var name = request.Name.Trim();
        if (name.Length == 0)
            return Problem("Give the conversation a name.", statusCode: 400);

        var renamed = await Mine(chatId).Where(c => c.Id == id).ExecuteUpdateAsync(s => s.SetProperty(c => c.Name, name), ct);
        return renamed == 0 ? NotFound() : NoContent();
    }

    [HttpDelete("{chatId:guid}/conversations/{id:guid}")]
    public async Task<IActionResult> DeleteConversation(Guid chatId, Guid id, CancellationToken ct)
    {
        if ((await FindAsync(chatId, ct)).Chat is null)
            return NotFound();

        return await Mine(chatId).Where(c => c.Id == id).ExecuteDeleteAsync(ct) == 0 ? NotFound() : NoContent();
    }

    /// <summary>Streams the answer as one JSON object per line.</summary>
    [HttpPost("{chatId:guid}/ask")]
    [EnableRateLimiting(Policies.Chat)]
    public async Task Ask(Guid chatId, QuestionRequest request, CancellationToken ct)
    {
        if ((await FindAsync(chatId, ct)).Chat is null)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var conversation = request.ConversationId is { } id
            ? await Mine(chatId).SingleOrDefaultAsync(c => c.Id == id, ct)
            : null;
        if (conversation is null && request.ConversationId is not null)
        {
            await Results.Problem("This conversation was deleted. Start a new one.", statusCode: 404).ExecuteAsync(HttpContext);
            return;
        }

        if (!await limits.TryUseQuestionAsync(UserId, ct))
        {
            await Results.Problem("You have reached today's question limit. Try again tomorrow.", statusCode: 429).ExecuteAsync(HttpContext);
            return;
        }

        var question = request.Question.Trim();
        var history = conversation is null ? [] : (await db.ChatMessages.Where(m => m.ConversationId == conversation.Id).OrderByDescending(m => m.Id).Take(6).ToListAsync(ct))
            .AsEnumerable().Reverse()
            .Select(m => new ChatTurn(m.FromUser, m.Text))
            .ToList();

        Response.ContentType = "application/x-ndjson; charset=utf-8";

        async Task Send(object line)
        {
            await Response.WriteAsync(JsonSerializer.Serialize(line, Json) + "\n", ct);
            await Response.Body.FlushAsync(ct);
        }

        // Named while the answer is being written, so nobody waits for it.
        var naming = conversation is null ? namer.NameAsync(question, ct) : null;

        try
        {
            await foreach (var part in answerer.AskAsync(chatId, question, history, ct))
            {
                if (part.Delta is not null)
                {
                    await Send(new { delta = part.Delta });
                    continue;
                }

                // Saved together, so there is never an empty conversation or half a turn.
                if (conversation is null)
                {
                    conversation = new ConversationRow { Id = Guid.NewGuid(), ChatId = chatId, UserId = UserId, Name = await naming! };
                    db.Conversations.Add(conversation);
                }
                conversation.UpdatedAt = DateTimeOffset.UtcNow;
                db.ChatMessages.AddRange(
                    new ChatMessageRow { ConversationId = conversation.Id, FromUser = true, Text = question, CreatedAt = DateTimeOffset.UtcNow },
                    new ChatMessageRow
                    {
                        ConversationId = conversation.Id, FromUser = false, Text = part.Final!,
                        CitationsJson = JsonSerializer.Serialize(part.Citations, Json), CreatedAt = DateTimeOffset.UtcNow
                    });
                await db.SaveChangesAsync(ct);
                await Send(new { final = part.Final, citations = part.Citations, conversation = new ConversationDto(conversation.Id, conversation.Name) });
            }
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            // The status code has already been sent, so the error travels in the stream.
            log.LogError(e, "chat answer failed");
            await Send(new { error = "The answer failed. Try again." });
        }
    }

    // Always by chat and person, so nobody can reach a conversation that isn't theirs.
    private IQueryable<ConversationRow> Mine(Guid chatId)
    {
        var me = UserId;
        return db.Conversations.Where(c => c.ChatId == chatId && c.UserId == me);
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
