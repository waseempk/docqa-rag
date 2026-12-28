using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DocQa.Infrastructure.Data;

/// <summary>Used only by "dotnet ef" to build migrations. It never connects with these settings at run time.</summary>
public class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<DocQaDbContext>
{
    public DocQaDbContext CreateDbContext(string[] args) => new(
        new DbContextOptionsBuilder<DocQaDbContext>()
            .UseNpgsql("Host=localhost;Database=design", npgsql => npgsql.UseVector())
            .Options);
}
