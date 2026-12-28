using DocQa.Api.Auth;
using DocQa.Api.Contracts;
using DocQa.Application.Chats;
using DocQa.Infrastructure.AI;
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
    Limits limits, DocumentLibrary library, UserAccounts accounts, ChatOwnership ownership, ILogger<ChatsController> log) : ControllerBase
{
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
        if (await limits.CheckChatsAsync(UserId, ct) is { } reason)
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

        var documents = await db.LibraryDocuments
            .Where(d => db.ChatDocuments.Any(l => l.ChatId == chatId && l.DocumentId == d.Id))
            .OrderBy(d => d.FileName)
            .Select(d => new { d.Id, d.FileName, d.Size, d.Status, d.Error, Figures = db.LibraryFigures.Count(f => f.DocumentId == d.Id) })   // not the file bytes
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

        await db.Chats.Where(c => c.Id == chatId).ExecuteDeleteAsync(ct);   // cascades to its conversations, not to the documents
        return NoContent();
    }

    [HttpPost("{chatId:guid}/members")]
    public async Task<IActionResult> AddMembers(Guid chatId, AddMembersRequest request, CancellationToken ct)
    {
        if (await RequireManageAsync(chatId, ct) is { } denied)
            return denied;

        var add = await db.Users
            .Where(u => u.IsActive && request.UserIds.Contains(u.Id) && !db.ChatMembers.Any(m => m.ChatId == chatId && m.UserId == u.Id))
            .Select(u => u.Id).ToListAsync(ct);
        db.ChatMembers.AddRange(add.Select(id => new ChatMemberRow { ChatId = chatId, UserId = id }));
        await db.SaveChangesAsync(ct);
        return NoContent();
    }

    /// <summary>Creates a user who can only ask questions, and adds them. Giving more rights is up to an admin.</summary>
    [HttpPost("{chatId:guid}/members/new")]
    public async Task<IActionResult> CreateMember(Guid chatId, NewMemberRequest request, CancellationToken ct)
    {
        if (await RequireManageAsync(chatId, ct) is { } denied)
            return denied;

        // Both or neither, so a failure doesn't leave an account that nobody knows about.
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var (user, refusal) = await accounts.CreateAsync(User, request.Email, request.DisplayName, request.Password,
            isAdmin: false, canCreateChats: false);
        if (refusal is not null)
            return Problem(refusal.Reason, statusCode: refusal.StatusCode);

        db.ChatMembers.Add(new ChatMemberRow { ChatId = chatId, UserId = user!.Id });
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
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
    [RequestSizeLimit(DocumentLibrary.MaxFileBytes + 64 * 1024)]
    public async Task<IActionResult> Upload(Guid chatId, IFormFile file, CancellationToken ct)
    {
        if (await RequireManageAsync(chatId, ct) is { } denied)
            return denied;

        return await library.UploadAsync(file, UserId, chatId, ct) is { } refusal
            ? Problem(refusal.Reason, statusCode: refusal.StatusCode)
            : Accepted();
    }

    /// <summary>Adds documents that are already in the repository.</summary>
    [HttpPost("{chatId:guid}/documents/from-repository")]
    public async Task<IActionResult> AddDocuments(Guid chatId, AddDocumentsRequest request, CancellationToken ct)
    {
        if (await RequireManageAsync(chatId, ct) is { } denied)
            return denied;

        return await library.AddToChatAsync(chatId, request.DocumentIds, ct) is { } refusal
            ? Problem(refusal.Reason, statusCode: refusal.StatusCode)
            : NoContent();
    }

    [HttpDelete("{chatId:guid}/documents/{documentId:guid}")]
    public async Task<IActionResult> RemoveDocument(Guid chatId, Guid documentId, CancellationToken ct)
    {
        if (await RequireManageAsync(chatId, ct) is { } denied)
            return denied;

        // It stays in the repository, and in the other chats that use it.
        var deleted = await db.ChatDocuments.Where(l => l.ChatId == chatId && l.DocumentId == documentId).ExecuteDeleteAsync(ct);
        return deleted == 0 ? NotFound() : NoContent();
    }

    [HttpGet("{chatId:guid}/figures/{figureId:guid}")]
    public async Task<IActionResult> Figure(Guid chatId, Guid figureId, CancellationToken ct)
    {
        if ((await FindAsync(chatId, ct)).Chat is null)
            return NotFound();

        // Only from a document of this chat, so other figures can't be read through it.
        var figure = await db.LibraryFigures.SingleOrDefaultAsync(f => f.Id == figureId
            && db.ChatDocuments.Any(l => l.ChatId == chatId && l.DocumentId == f.DocumentId), ct);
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

        UsageSource.Current = UsageSource.Chat(chatId);   // the tokens of this question count for this chat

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
            await Send(new { error = AiErrors.Explain(e) ?? "The answer failed. Try again." });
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
