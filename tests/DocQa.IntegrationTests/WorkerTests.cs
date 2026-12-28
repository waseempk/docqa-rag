using System.Text;
using DocQa.Application.Rag;
using DocQa.Infrastructure.AI;
using DocQa.Infrastructure.Data;
using DocQa.Worker;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging.Abstractions;
using Testcontainers.PostgreSql;

namespace DocQa.IntegrationTests;

public class IsolatedExtractorTests
{
    [Fact]
    public async Task Text_comes_back_from_the_child_process()
    {
        var content = await new IsolatedExtractor().ExtractAsync("a.txt", "Grüße €"u8.ToArray(), default);
        Assert.Equal("Grüße €", Assert.Single(content.Pages).Text);
    }

    [Fact]
    public async Task A_broken_file_is_reported_without_details()
    {
        var e = await Assert.ThrowsAsync<InvalidDataException>(() =>
            new IsolatedExtractor().ExtractAsync("a.pdf", "not a pdf"u8.ToArray(), default));
        Assert.Equal("The file could not be read.", e.Message);
    }

    [Fact]
    public async Task A_slow_file_is_stopped()
    {
        var extractor = new IsolatedExtractor { Timeout = TimeSpan.FromMilliseconds(1) };
        var e = await Assert.ThrowsAsync<InvalidDataException>(() => extractor.ExtractAsync("a.txt", "x"u8.ToArray(), default));
        Assert.Equal("The file took too long to read.", e.Message);
    }
}

/// <summary>The queue rules, driven step by step without the background loop.</summary>
public sealed class DocumentQueueTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("pgvector/pgvector:pg17").Build();
    private Factory _factory = null!;

    public async Task InitializeAsync()
    {
        await _db.StartAsync();
        await DatabaseSetup.RunAsync(_db.GetConnectionString(), _db.GetConnectionString());
        _factory = new Factory(_db.GetConnectionString());
        await using var db = _factory.CreateDbContext();
        db.Users.Add(new AppUser { Id = "u", DisplayName = "U" });
        await db.SaveChangesAsync();
    }

    public Task DisposeAsync() => _db.DisposeAsync().AsTask();

    private DocumentProcessor Worker(IEmbeddingGenerator<string, Embedding<float>> embedder) => new(
        _factory, new IsolatedExtractor(), new FigureDescriber(new FakeModel(), new FigureOptions(), NullLogger<FigureDescriber>.Instance), embedder, new ChunkingOptions { Size = 600, Overlap = 100 }, new FakeModels(),
        NullLogger<DocumentProcessor>.Instance);

    private async Task<Guid> AddAsync(string name, int attempts = 0, DateTimeOffset? lockedUntil = null)
    {
        await using var db = _factory.CreateDbContext();
        var row = new LibraryDocumentRow
        {
            Id = Guid.NewGuid(), UploadedById = "u", FileName = name, Content = Encoding.UTF8.GetBytes("text"),
            Attempts = attempts, LockedUntil = lockedUntil
        };
        db.LibraryDocuments.Add(row);
        await db.SaveChangesAsync();
        return row.Id;
    }

    private async Task<LibraryDocumentRow> GetAsync(Guid id)
    {
        await using var db = _factory.CreateDbContext();
        return await db.LibraryDocuments.SingleAsync(d => d.Id == id);
    }

    [Fact]
    public async Task Two_workers_never_take_the_same_document()
    {
        foreach (var i in Enumerable.Range(0, 4))
            await AddAsync($"{i}.txt");

        var took = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Worker(new FakeEmbeddings()).ProcessNextAsync(default)));

        await using var db = _factory.CreateDbContext();
        Assert.Equal(4, took.Count(t => t));
        Assert.All(await db.LibraryDocuments.ToListAsync(), d => Assert.Equal((DocumentStatus.Ready, 1), (d.Status, d.Attempts)));
        Assert.Equal(4, await db.LibraryChunks.CountAsync());
    }

    [Fact]
    public async Task An_ai_outage_is_retried_later_and_given_up_after_three_attempts()
    {
        var id = await AddAsync("a.txt");
        var worker = Worker(new BrokenEmbeddings());

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            Assert.True(await worker.ProcessNextAsync(default));
            Assert.False(await worker.ProcessNextAsync(default));   // waiting for its next turn, or finished
            await using var db = _factory.CreateDbContext();
            await db.LibraryDocuments.ExecuteUpdateAsync(s => s.SetProperty(d => d.LockedUntil, DateTimeOffset.UtcNow.AddSeconds(-1)));
        }

        var row = await GetAsync(id);
        Assert.Equal((DocumentStatus.Failed, 3), (row.Status, row.Attempts));
        Assert.DoesNotContain("secret detail", row.Error);
    }

    [Fact]
    public async Task A_file_that_keeps_killing_the_worker_is_given_up()
    {
        var id = await AddAsync("killer.txt", attempts: 3, lockedUntil: DateTimeOffset.UtcNow.AddMinutes(-1));

        Assert.False(await Worker(new FakeEmbeddings()).ProcessNextAsync(default));

        Assert.Equal(DocumentStatus.Failed, (await GetAsync(id)).Status);
    }

    [Fact]
    public async Task A_document_waits_until_a_provider_is_set_up()
    {
        var id = await AddAsync("a.txt", attempts: DocumentProcessor.MaxAttempts - 1);
        await Worker(new BrokenEmbeddings(new AiNotConfiguredException("not set up"))).ProcessNextAsync(default);

        var row = await GetAsync(id);
        Assert.Equal((DocumentStatus.Pending, DocumentProcessor.MaxAttempts - 1), (row.Status, row.Attempts));
        Assert.True(row.LockedUntil > DateTimeOffset.UtcNow);
    }

    private sealed class BrokenEmbeddings(Exception? error = null) : IEmbeddingGenerator<string, Embedding<float>>
    {
        public Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(IEnumerable<string> values,
            EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default) =>
            throw error ?? new HttpRequestException("secret detail");

        public object? GetService(Type serviceType, object? serviceKey = null) => null;
        public void Dispose() { }
    }
}
