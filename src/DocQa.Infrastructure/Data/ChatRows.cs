using Pgvector;

namespace DocQa.Infrastructure.Data;

// A "chat" is a set of documents shared by its members.

public class ChatRow
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public required string OwnerId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public List<ChatMemberRow> Members { get; set; } = [];
}

public class ChatMemberRow
{
    public Guid ChatId { get; set; }
    public required string UserId { get; set; }
    public AppUser? User { get; set; }
}

public enum DocumentStatus { Pending, Ready, Failed }

/// <summary>A document in the shared repository. Chats use it through ChatDocumentRow.</summary>
public class LibraryDocumentRow
{
    public Guid Id { get; set; }
    public required string UploadedById { get; set; }
    public required string FileName { get; set; }
    public long Size { get; set; }
    public required byte[] Content { get; set; }
    public DocumentStatus Status { get; set; }
    public string? Error { get; set; }
    public int ChunkCount { get; set; }
    public string? EmbeddingModel { get; set; }   // what made the vectors, see IAiModels
    public int Attempts { get; set; }
    public DateTimeOffset? LockedUntil { get; set; }   // a worker has it, or it is waiting for a retry
    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary>Says that a chat uses a document. Every search goes through this.</summary>
public class ChatDocumentRow
{
    public Guid ChatId { get; set; }
    public Guid DocumentId { get; set; }
}

public class LibraryChunkRow
{
    public long Id { get; set; }
    public Guid DocumentId { get; set; }
    public int Index { get; set; }
    public int? Page { get; set; }
    public Guid? FigureId { get; set; }   // set when Text describes a figure
    public required string Text { get; set; }
    public required Vector Embedding { get; set; }
}

/// <summary>A picture or chart from a document, as shown next to an answer.</summary>
public class LibraryFigureRow
{
    public Guid Id { get; set; }
    public Guid DocumentId { get; set; }
    public required string MediaType { get; set; }
    public required byte[] Content { get; set; }
}

/// <summary>One person's private conversation inside a chat. Everyone can have several.</summary>
public class ConversationRow
{
    public Guid Id { get; set; }
    public Guid ChatId { get; set; }
    public required string UserId { get; set; }
    public required string Name { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class ChatMessageRow
{
    public long Id { get; set; }
    public Guid ConversationId { get; set; }
    public bool FromUser { get; set; }
    public required string Text { get; set; }
    public string? CitationsJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
