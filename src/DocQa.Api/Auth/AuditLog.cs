using System.Security.Claims;
using DocQa.Infrastructure.Data;

namespace DocQa.Api.Auth;

/// <summary>Records administrative changes in the database.</summary>
public class AuditLog(DocQaDbContext db)
{
    public async Task WriteAsync(ClaimsPrincipal actor, string action, string target)
    {
        db.AuditEntries.Add(new AuditEntry
        {
            At = DateTimeOffset.UtcNow,
            Actor = actor.FindFirstValue(ClaimTypes.Email) ?? "unknown",
            Action = action,
            Target = target
        });
        await db.SaveChangesAsync();
    }
}
