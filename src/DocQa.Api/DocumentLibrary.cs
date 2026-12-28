using DocQa.Application.Chats;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace DocQa.Api;

public record Refusal(string Reason, int StatusCode = 400);

/// <summary>
/// The shared repository. Every document is stored and embedded once, and any number of chats can use it.
/// An upload in a chat goes here too, and is linked to that chat.
/// </summary>
public class DocumentLibrary(DocQaDbContext db, Limits limits)
{
    public const long MaxFileBytes = 10 * 1024 * 1024;
    private const int MaxDocumentsPerChat = 50;

    /// <summary>Null when it worked, otherwise the reason.</summary>
    public async Task<Refusal?> UploadAsync(IFormFile file, string userId, Guid? chatId, CancellationToken ct)
    {
        var name = Path.GetFileName(file.FileName).Trim();
        if (name.Length is 0 or > 200)
            return new("The file name must be 1 to 200 characters.");
        if (!SupportedFiles.Contains(name))
            return new("Upload a PDF, DOCX, TXT or MD file.");
        if (file.Length is 0 or > MaxFileBytes)
            return new("The file must not be empty or larger than 10 MB.");
        if (chatId is not null && await db.ChatDocuments.CountAsync(l => l.ChatId == chatId, ct) >= MaxDocumentsPerChat)
            return new($"A chat can hold {MaxDocumentsPerChat} documents.");

        // Answers cite the file name, so two documents must not share one.
        var taken = new Refusal($"The repository already has a file named \"{name}\". Choose that one, or rename yours.", 409);
        if (await db.LibraryDocuments.AnyAsync(d => d.FileName == name, ct))
            return taken;

        if (await limits.CheckStorageAsync(userId, file.Length, ct) is { } reason)
            return new(reason);
        if (!await limits.TryUseUploadAsync(userId, ct))
            return new("You have reached today's upload limit. Try again tomorrow.", 429);

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, ct);
        var document = new LibraryDocumentRow
        {
            Id = Guid.NewGuid(),
            UploadedById = userId,
            FileName = name,
            Size = file.Length,
            Content = buffer.ToArray(),
            Status = DocumentStatus.Pending,
            CreatedAt = DateTimeOffset.UtcNow
        };
        db.LibraryDocuments.Add(document);
        if (chatId is { } chat)
            db.ChatDocuments.Add(new ChatDocumentRow { ChatId = chat, DocumentId = document.Id });

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return taken;   // someone uploaded the same name at the same moment
        }
        return null;
    }

    /// <summary>Lets a chat use documents from the repository. Null when it worked, otherwise the reason.</summary>
    public async Task<Refusal?> AddToChatAsync(Guid chatId, Guid[] documentIds, CancellationToken ct)
    {
        var inChat = await db.ChatDocuments.Where(l => l.ChatId == chatId).Select(l => l.DocumentId).ToListAsync(ct);
        if (inChat.Union(documentIds).Count() > MaxDocumentsPerChat)
            return new($"A chat can hold {MaxDocumentsPerChat} documents.");

        // Skips documents that were deleted meanwhile or are already in the chat.
        await db.Database.ExecuteSqlAsync($"""
            INSERT INTO chat_documents ("ChatId", "DocumentId")
            SELECT {chatId}, "Id" FROM library_documents WHERE "Id" = ANY({documentIds})
            ON CONFLICT DO NOTHING
            """, ct);
        return null;
    }
}
