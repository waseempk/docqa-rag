using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Pgvector;

namespace DocQa.Infrastructure.Data;

public class DocumentRow
{
    public required string Source { get; set; }
    public required string Version { get; set; }
    public List<ChunkRow> Chunks { get; set; } = [];
}

public class ChunkRow
{
    public long Id { get; set; }
    public required string Source { get; set; }
    public int Index { get; set; }
    public required string Text { get; set; }
    public required Vector Embedding { get; set; }
}

public class DocQaDbContext(DbContextOptions<DocQaDbContext> options) : IdentityUserContext<AppUser>(options)
{
    // What text-embedding-3-small makes. Shorter vectors are filled up with zeros, longer ones need a migration.
    public const int EmbeddingSize = 1536;

    public DbSet<DocumentRow> Documents => Set<DocumentRow>();
    public DbSet<ChunkRow> Chunks => Set<ChunkRow>();
    public DbSet<ChatRow> Chats => Set<ChatRow>();
    public DbSet<ChatMemberRow> ChatMembers => Set<ChatMemberRow>();
    public DbSet<ChatDocumentRow> ChatDocuments => Set<ChatDocumentRow>();
    public DbSet<LibraryDocumentRow> LibraryDocuments => Set<LibraryDocumentRow>();
    public DbSet<LibraryChunkRow> LibraryChunks => Set<LibraryChunkRow>();
    public DbSet<LibraryFigureRow> LibraryFigures => Set<LibraryFigureRow>();
    public DbSet<ConversationRow> Conversations => Set<ConversationRow>();
    public DbSet<ChatMessageRow> ChatMessages => Set<ChatMessageRow>();
    public DbSet<TicketRow> Tickets => Set<TicketRow>();
    public DbSet<UsageRow> Usage => Set<UsageRow>();
    public DbSet<AiConnectionRow> AiConnections => Set<AiConnectionRow>();
    public DbSet<AiModelRow> AiModels => Set<AiModelRow>();
    public DbSet<AiUsageRow> AiUsage => Set<AiUsageRow>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);   // Identity tables

        model.HasPostgresExtension("vector");

        model.Entity<ChatRow>(c =>
        {
            c.ToTable("chats");
            c.Property(x => x.Name).HasMaxLength(100);
            c.HasOne<AppUser>().WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Restrict);
            c.HasMany(x => x.Members).WithOne().HasForeignKey(x => x.ChatId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<ChatMemberRow>(m =>
        {
            m.ToTable("chat_members");
            m.HasKey(x => new { x.ChatId, x.UserId });
            m.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<LibraryDocumentRow>(d =>
        {
            d.ToTable("library_documents");
            d.Property(x => x.FileName).HasMaxLength(200);
            d.Property(x => x.EmbeddingModel).HasMaxLength(250);
            d.HasIndex(x => x.FileName).IsUnique();
            d.HasIndex(x => x.Status);
            d.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UploadedById).OnDelete(DeleteBehavior.Restrict);
        });

        // Deleting a chat or a document removes the link, never the other side.
        model.Entity<ChatDocumentRow>(l =>
        {
            l.ToTable("chat_documents");
            l.HasKey(x => new { x.ChatId, x.DocumentId });
            l.HasOne<ChatRow>().WithMany().HasForeignKey(x => x.ChatId).OnDelete(DeleteBehavior.Cascade);
            l.HasOne<LibraryDocumentRow>().WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<ConversationRow>(c =>
        {
            c.ToTable("chat_conversations");
            c.Property(x => x.Name).HasMaxLength(100);
            c.HasIndex(x => new { x.ChatId, x.UserId, x.UpdatedAt });
            c.HasOne<ChatRow>().WithMany().HasForeignKey(x => x.ChatId).OnDelete(DeleteBehavior.Cascade);
            c.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<ChatMessageRow>(m =>
        {
            m.ToTable("chat_messages");
            m.HasIndex(x => new { x.ConversationId, x.Id });
            m.HasOne<ConversationRow>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<LibraryChunkRow>(c =>
        {
            c.ToTable("library_chunks");
            c.Property(x => x.Embedding).HasColumnType($"vector({EmbeddingSize})");
            c.HasOne<LibraryDocumentRow>().WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<LibraryFigureRow>(f =>
        {
            f.ToTable("library_figures");
            f.HasOne<LibraryDocumentRow>().WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<TicketRow>(t =>
        {
            t.ToTable("tickets");
            t.Property(x => x.Id).HasIdentityOptions(startValue: 5001);
            t.HasIndex(x => x.DraftId).IsUnique();
        });

        model.Entity<UsageRow>(u =>
        {
            u.ToTable("usage_counts");
            u.HasKey(x => new { x.UserId, x.Day, x.Kind });
            u.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<AiConnectionRow>(c =>
        {
            c.ToTable("ai_connections");
            c.HasKey(x => x.Provider);
        });

        model.Entity<AiModelRow>(m =>
        {
            m.ToTable("ai_models");
            m.HasKey(x => x.Purpose);
        });

        model.Entity<AiUsageRow>(u =>
        {
            u.ToTable("ai_usage");
            u.Property(x => x.CostUsd).HasColumnType("numeric(18,9)");   // one short question costs far less than a cent
            u.HasIndex(x => x.At);
        });

        // No link to the users table, so entries outlive the people in them.
        model.Entity<AuditEntry>().ToTable("audit_entries");

        model.Entity<DocumentRow>(d =>
        {
            d.ToTable("documents");
            d.HasKey(x => x.Source);
            d.HasMany(x => x.Chunks).WithOne().HasForeignKey(x => x.Source).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<ChunkRow>(c =>
        {
            c.ToTable("chunks");
            c.Property(x => x.Embedding).HasColumnType($"vector({EmbeddingSize})");
        });
    }
}
