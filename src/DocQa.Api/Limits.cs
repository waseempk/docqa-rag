using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace DocQa.Api;

/// <summary>What one person may use. Change it in the "Limits" section of the settings.</summary>
public class LimitOptions
{
    public int ChatsPerUser { get; set; } = 50;
    public int StorageMbPerUser { get; set; } = 500;
    public int QuestionsPerDay { get; set; } = 200;
    public int UploadsPerDay { get; set; } = 100;
}

public class Limits(DocQaDbContext db, LimitOptions options)
{
    public Task<bool> TryUseQuestionAsync(string userId, CancellationToken ct) => TryUseAsync(userId, "question", options.QuestionsPerDay, ct);
    public Task<bool> TryUseUploadAsync(string userId, CancellationToken ct) => TryUseAsync(userId, "upload", options.UploadsPerDay, ct);

    /// <summary>Null if this person may own one more chat, otherwise the reason.</summary>
    public async Task<string?> CheckChatsAsync(string ownerId, CancellationToken ct) =>
        await db.Chats.CountAsync(c => c.OwnerId == ownerId, ct) >= options.ChatsPerUser
            ? $"One person can own {options.ChatsPerUser} chats."
            : null;

    /// <summary>Null if this person may upload this many more bytes, otherwise the reason.</summary>
    public async Task<string?> CheckStorageAsync(string userId, long moreBytes, CancellationToken ct)
    {
        var used = await db.LibraryDocuments.Where(d => d.UploadedById == userId).SumAsync(d => d.Size, ct);
        return used + moreBytes > options.StorageMbPerUser * 1024L * 1024
            ? $"One person can store {options.StorageMbPerUser} MB of documents."
            : null;
    }

    // Counts and checks in one statement, so many requests at once can't slip past the limit.
    // It is a separate table because clearing the chat history must not reset the count.
    private async Task<bool> TryUseAsync(string userId, string kind, int limit, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return await db.Database.ExecuteSqlAsync($"""
            INSERT INTO usage_counts AS u ("UserId", "Day", "Kind", "Count")
            SELECT {userId}, {today}, {kind}, 1 WHERE {limit} > 0
            ON CONFLICT ("UserId", "Day", "Kind") DO UPDATE SET "Count" = u."Count" + 1 WHERE u."Count" < {limit}
            """, ct) == 1;
    }
}
