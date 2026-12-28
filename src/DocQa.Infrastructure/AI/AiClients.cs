using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;

namespace DocQa.Infrastructure.AI;

/// <summary>Makes the clients for the current settings, and new ones when the settings change.</summary>
public class AiClients(AiSettingsStore store, IEnumerable<IAiProvider> providers, UsageRecorder recorder)
{
    private volatile Made<IChatClient>? _chat;
    private volatile Made<IEmbeddingGenerator<string, Embedding<float>>>? _embeddings;

    private record Made<T>(AiModel Model, AiConnection Connection, T Client);

    public async ValueTask<IChatClient> ChatAsync(CancellationToken ct)
    {
        var settings = await store.GetAsync(ct);
        var (model, connection) = (settings.Chat, settings.ConnectionOf(settings.Chat));
        if (_chat is { } made && made.Model == model && made.Connection == connection)
            return made.Client;

        var provider = Provider(model, connection);
        var client = new ResilientChatClient(   // each model call is retried on its own
            new RecordingChatClient(provider.CreateChatClient(connection, model.Model), model, recorder),
            provider.Timeout, provider.NeedsKey);
        _chat = new(model, connection, client);
        return client;
    }

    public async ValueTask<IEmbeddingGenerator<string, Embedding<float>>> EmbeddingsAsync(CancellationToken ct)
    {
        var settings = await store.GetAsync(ct);
        var (model, connection) = (settings.Embeddings, settings.ConnectionOf(settings.Embeddings));
        if (_embeddings is { } made && made.Model == model && made.Connection == connection)
            return made.Client;

        var client = new FixedSizeEmbeddings(
            new RecordingEmbeddings(Provider(model, connection).CreateEmbeddingGenerator(connection, model.Model), model, recorder));
        _embeddings = new(model, connection, client);
        return client;
    }

    public IAiProvider Provider(AiModel model, AiConnection connection)
    {
        var provider = providers.FirstOrDefault(p => p.Name == model.Provider);
        if (provider is null || model.Model.Length == 0)
            throw new AiNotConfiguredException("No AI model is chosen yet. An administrator can do that under Settings.");
        if (provider.NeedsKey ? string.IsNullOrEmpty(connection.ApiKey) : string.IsNullOrEmpty(connection.Endpoint))
            throw new AiNotConfiguredException($"{provider.Name} is not set up yet. An administrator can do that under Settings.");
        return provider;
    }
}

/// <summary>What the app is given at start. Looks up the real client for every call.</summary>
public sealed class CurrentChatClient(AiClients clients) : IChatClient
{
    public async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
        await (await clients.ChatAsync(cancellationToken)).GetResponseAsync(messages, options, cancellationToken);

    public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var client = await clients.ChatAsync(cancellationToken);
        await foreach (var update in client.GetStreamingResponseAsync(messages, options, cancellationToken))
            yield return update;
    }

    public object? GetService(Type serviceType, object? serviceKey = null) => null;
    public void Dispose() { }
}

public sealed class CurrentEmbeddings(AiClients clients) : IEmbeddingGenerator<string, Embedding<float>>
{
    public async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default) =>
        await (await clients.EmbeddingsAsync(cancellationToken)).GenerateAsync(values, options, cancellationToken);

    public object? GetService(Type serviceType, object? serviceKey = null) => null;
    public void Dispose() { }
}

/// <summary>
/// The database stores vectors of one size. Many local models make shorter ones: adding zeros changes neither their
/// length nor the angle between two of them, so the search works the same.
/// </summary>
public sealed class FixedSizeEmbeddings(IEmbeddingGenerator<string, Embedding<float>> inner)
    : DelegatingEmbeddingGenerator<string, Embedding<float>>(inner)
{
    private const int Size = Data.DocQaDbContext.EmbeddingSize;

    public override async Task<GeneratedEmbeddings<Embedding<float>>> GenerateAsync(
        IEnumerable<string> values, EmbeddingGenerationOptions? options = null, CancellationToken cancellationToken = default)
    {
        var result = await base.GenerateAsync(values, options, cancellationToken);
        foreach (var embedding in result)
        {
            if (embedding.Vector.Length > Size)
                throw new AiNotConfiguredException($"This model makes vectors of {embedding.Vector.Length} numbers. At most {Size} fit in the database.");
            if (embedding.Vector.Length == Size)
                continue;
            var padded = new float[Size];
            embedding.Vector.Span.CopyTo(padded);
            embedding.Vector = padded;
        }
        return result;
    }
}
