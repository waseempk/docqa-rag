using System.Security.Claims;
using DocQa.Api.Auth;
using DocQa.Api.Contracts;
using DocQa.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DocQa.Api.Controllers;

/// <summary>What people who can create chats choose from: every document in the repository, and every active user.</summary>
[ApiController]
[Authorize(Policy = Policies.CreateChats)]
public class DocumentsController(DocQaDbContext db, DocumentLibrary library, AuditLog audit) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private bool IsAdmin => User.HasClaim(c => c.Type == Claims.Admin);

    // Says how many chats use a document, not which. Only someone who may delete it can ask that, see Chats below.
    [HttpGet("api/documents")]
    public async Task<IEnumerable<LibraryDocumentDto>> List(CancellationToken ct)
    {
        var (me, admin) = (UserId, IsAdmin);
        return await db.LibraryDocuments
            .OrderBy(d => d.FileName)
            .Select(d => new LibraryDocumentDto(d.Id, d.FileName, d.Size, d.Status.ToString(), d.Error,
                db.LibraryFigures.Count(f => f.DocumentId == d.Id),
                db.Users.Where(u => u.Id == d.UploadedById).Select(u => u.DisplayName).First(),
                db.ChatDocuments.Count(l => l.DocumentId == d.Id),
                admin || d.UploadedById == me))
            .ToListAsync(ct);
    }

    [HttpPost("api/documents")]
    [RequestSizeLimit(DocumentLibrary.MaxFileBytes + 64 * 1024)]
    public async Task<IActionResult> Upload(IFormFile file, CancellationToken ct) =>
        await library.UploadAsync(file, UserId, chatId: null, ct) is { } refusal
            ? Problem(refusal.Reason, statusCode: refusal.StatusCode)
            : Accepted();

    /// <summary>The names of the chats that lose this document when it is deleted, for the warning before that.</summary>
    [HttpGet("api/documents/{id:guid}/chats")]
    public async Task<IActionResult> Chats(Guid id, CancellationToken ct) =>
        (await FindDeletableAsync(id, ct)).Denied ?? Ok(await db.Chats
            .Where(c => db.ChatDocuments.Any(l => l.ChatId == c.Id && l.DocumentId == id))
            .OrderBy(c => c.Name).Select(c => c.Name).ToListAsync(ct));

    /// <summary>Deletes it for every chat, so only the person who uploaded it or an admin may.</summary>
    [HttpDelete("api/documents/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var (fileName, denied) = await FindDeletableAsync(id, ct);
        if (denied is not null)
            return denied;

        await db.LibraryDocuments.Where(d => d.Id == id).ExecuteDeleteAsync(ct);   // cascades to its text, figures and links
        await audit.WriteAsync(User, "deleted a document from the repository", fileName!);
        return NoContent();
    }

    private async Task<(string? FileName, IActionResult? Denied)> FindDeletableAsync(Guid id, CancellationToken ct)
    {
        var document = await db.LibraryDocuments.Where(d => d.Id == id)
            .Select(d => new { d.FileName, d.UploadedById }).SingleOrDefaultAsync(ct);
        if (document is null)
            return (null, NotFound());
        return IsAdmin || document.UploadedById == UserId ? (document.FileName, null) : (null, Forbid());
    }

    [HttpGet("api/people")]
    public async Task<IEnumerable<PersonDto>> People(CancellationToken ct) =>
        await db.Users.Where(u => u.IsActive).OrderBy(u => u.DisplayName)
            .Select(u => new PersonDto(u.Id, u.Email!, u.DisplayName)).ToListAsync(ct);
}
