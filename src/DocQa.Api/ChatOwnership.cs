using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DocQa.Api;

/// <summary>
/// Gives a chat to another member. Only to someone who is already a member, so an admin can't use it to get
/// into a chat they weren't invited to.
/// </summary>
public class ChatOwnership(DocQaDbContext db, Limits limits)
{
    /// <summary>Null when it worked, otherwise the reason.</summary>
    public async Task<string?> TransferAsync(Guid chatId, string newOwnerId, CancellationToken ct)
    {
        var allowed = await db.ChatMembers.AnyAsync(m => m.ChatId == chatId && m.UserId == newOwnerId
            && m.User!.IsActive && (m.User.CanCreateChats || m.User.IsAdmin), ct);
        if (!allowed)
            return "The new owner must be an active member of this chat who can create chats.";

        var size = await db.ChatDocuments.Where(d => d.ChatId == chatId).SumAsync(d => d.Size, ct);
        if (await limits.CheckOwnerAsync(newOwnerId, moreChats: 1, moreBytes: size, ct) is { } reason)
            return reason;

        await db.Chats.Where(c => c.Id == chatId).ExecuteUpdateAsync(s => s.SetProperty(c => c.OwnerId, newOwnerId), ct);
        return null;
    }
}
