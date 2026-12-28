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

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);   // Identity tables

        model.HasPostgresExtension("vector");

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
