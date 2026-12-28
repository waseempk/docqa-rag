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
    // text-embedding-3-small produces 1536 numbers. A different model needs a migration.
    public const int EmbeddingSize = 1536;

    public DbSet<DocumentRow> Documents => Set<DocumentRow>();
    public DbSet<ChunkRow> Chunks => Set<ChunkRow>();
    public DbSet<ChatRow> Chats => Set<ChatRow>();
    public DbSet<ChatMemberRow> ChatMembers => Set<ChatMemberRow>();
    public DbSet<ChatDocumentRow> ChatDocuments => Set<ChatDocumentRow>();
    public DbSet<ChatChunkRow> ChatChunks => Set<ChatChunkRow>();
    public DbSet<ChatFigureRow> ChatFigures => Set<ChatFigureRow>();
    public DbSet<ConversationRow> Conversations => Set<ConversationRow>();
    public DbSet<ChatMessageRow> ChatMessages => Set<ChatMessageRow>();
    public DbSet<TicketRow> Tickets => Set<TicketRow>();
    public DbSet<UsageRow> Usage => Set<UsageRow>();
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

        model.Entity<ChatDocumentRow>(d =>
        {
            d.ToTable("chat_documents");
            d.Property(x => x.FileName).HasMaxLength(200);
            d.HasIndex(x => new { x.ChatId, x.FileName }).IsUnique();
            d.HasIndex(x => x.Status);
            d.HasOne<ChatRow>().WithMany().HasForeignKey(x => x.ChatId).OnDelete(DeleteBehavior.Cascade);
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

        model.Entity<ChatChunkRow>(c =>
        {
            c.ToTable("chat_chunks");
            c.Property(x => x.Embedding).HasColumnType($"vector({EmbeddingSize})");
            c.HasIndex(x => x.ChatId);
            c.HasOne<ChatDocumentRow>().WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<ChatFigureRow>(f =>
        {
            f.ToTable("chat_figures");
            f.HasOne<ChatDocumentRow>().WithMany().HasForeignKey(x => x.DocumentId).OnDelete(DeleteBehavior.Cascade);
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
