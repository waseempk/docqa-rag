using System.Net;
using DocQa.Api.Contracts;
using DocQa.Infrastructure.AI;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;

namespace DocQa.Api;

/// <summary>Changes the AI settings. Everything is tried out first, so a mistake doesn't stop the app from answering.</summary>
public class AiAdministration(
    DocQaDbContext db, AiSettingsStore store, AiClients clients, AiSecrets secrets, IEnumerable<IAiProvider> providers, ILogger<AiAdministration> log)
{
    private static readonly string[] NotForChat =
        ["embed", "whisper", "tts", "dall-e", "image", "audio", "realtime", "moderation", "transcribe", "sora", "rerank", "gpt-live"];

    public IAiProvider? Provider(string name) => providers.FirstOrDefault(p => p.Name == name);

    public async Task<AiSettingsDto> GetAsync(CancellationToken ct)
    {
        var settings = await store.GetAsync(ct);
        var stored = await db.AiConnections.AsNoTracking().Where(c => c.ProtectedKey != null).Select(c => c.Provider).ToListAsync(ct);
        var connections = providers.Select(p =>
        {
            var c = settings.Connections[p.Name];
            var hasKey = !string.IsNullOrEmpty(c.ApiKey);
            return new AiConnectionDto(p.Name, hasKey, hasKey && c.ApiKey!.Length >= 20 ? c.ApiKey[^4..] : null,
                hasKey && !stored.Contains(p.Name), c.Endpoint, p.NeedsKey ? hasKey : c.Endpoint is not null,
                settings.Chat.Provider == p.Name || settings.Embeddings.Provider == p.Name, p.HasEmbeddings);
        }).ToList();
        var refresh = await db.LibraryDocuments.CountAsync(d => d.Status == DocumentStatus.Ready && d.EmbeddingModel != settings.Embeddings.Id, ct);
        return new AiSettingsDto(connections, Dto(settings.Chat), Dto(settings.Embeddings), refresh);

        static AiModelDto Dto(AiModel m) => new(m.Provider, m.Model, m.PriceIn, m.PriceOut);
    }

    /// <summary>Null when saved, otherwise the reason it was refused.</summary>
    public async Task<string?> SaveConnectionAsync(IAiProvider provider, AiConnectionRequest request, CancellationToken ct)
    {
        var key = string.IsNullOrWhiteSpace(request.ApiKey) ? null : request.ApiKey.Trim();
        if (key?.Any(c => c is < '!' or > '~') == true)
            return "The key contains characters that a key can't have. Copy it again.";

        string? endpoint = null;
        if (provider.NeedsKey)
        {
            if (key is null)
                return "Enter the API key.";
        }
        else
        {
            if (CheckEndpoint(request.Endpoint, out endpoint) is { } wrong)
                return wrong;
            // A stored key is kept only for the server it was entered for. It must never go to another one.
            var current = (await store.GetAsync(ct)).Connections[provider.Name];
            if (key is null && current.Endpoint == endpoint)
                key = current.ApiKey;
        }

        if (await TryAsync(token => provider.ListModelsAsync(new AiConnection(key, endpoint), token), ct) is { } reason)
            return reason;

        var row = await db.AiConnections.SingleOrDefaultAsync(c => c.Provider == provider.Name, ct);
        if (row is null)
            db.AiConnections.Add(row = new AiConnectionRow { Provider = provider.Name });
        row.ProtectedKey = key is null ? null : secrets.Protect(key);
        row.Endpoint = endpoint;
        await db.SaveChangesAsync(ct);
        store.Forget();
        return null;
    }

    public async Task<string?> RemoveConnectionAsync(IAiProvider provider, CancellationToken ct)
    {
        var settings = await store.GetAsync(ct);
        var inUse = settings.Chat.Provider == provider.Name || settings.Embeddings.Provider == provider.Name;
        if (inUse && (!provider.NeedsKey || store.KeyFromServer(provider.Name) is null))
            return "A model of this provider is in use. Choose another model first.";

        await db.AiConnections.Where(c => c.Provider == provider.Name).ExecuteDeleteAsync(ct);
        store.Forget();
        return null;
    }

    public async Task<(string? Reason, IReadOnlyList<AiModelOption> Models)> ListModelsAsync(IAiProvider provider, bool embeddings, CancellationToken ct)
    {
        var connection = (await store.GetAsync(ct)).Connections[provider.Name];
        IReadOnlyList<string> models = [];
        string? reason = null;
        if (provider.NeedsKey ? string.IsNullOrEmpty(connection.ApiKey) : connection.Endpoint is null)
            models = ModelPrices.ModelsOf(provider.Name);
        else
            reason = await TryAsync(async token => models = await provider.ListModelsAsync(connection, token), ct);

        return (reason, models
            .Where(m => embeddings ? m.Contains("embed", StringComparison.OrdinalIgnoreCase) || !provider.NeedsKey
                : !NotForChat.Any(n => m.Contains(n, StringComparison.OrdinalIgnoreCase)))
            .Order(StringComparer.OrdinalIgnoreCase)
            .Select(m => ModelPrices.Find(provider.Name, m) is { } price ? new AiModelOption(m, price.In, price.Out) : new AiModelOption(m, null, null))
            .ToList());
    }

    public async Task<string?> SaveModelsAsync(AiModelsRequest request, CancellationToken ct)
    {
        var chat = Model(request.Chat);
        var embeddings = Model(request.Embeddings) with { PriceOut = 0 };
        var settings = await store.GetAsync(ct);

        if (chat.Id != settings.Chat.Id && await TryAsync(token => TryChatAsync(chat, settings.ConnectionOf(chat), token), ct) is { } chatReason)
            return $"{chat.Model} can't be used for answers. {chatReason}";
        if (Provider(embeddings.Provider) is { HasEmbeddings: false })
            return $"{embeddings.Provider} has no models for searching. Choose another provider for that.";
        if (embeddings.Id != settings.Embeddings.Id && await TryAsync(token => TryEmbeddingsAsync(embeddings, settings.ConnectionOf(embeddings), token), ct) is { } reason)
            return $"{embeddings.Model} can't be used for searching. {reason}";

        await SaveAsync(AiModelRow.Chat, chat);
        await SaveAsync(AiModelRow.Embeddings, embeddings);
        await db.SaveChangesAsync(ct);
        store.Forget();
        return null;

        static AiModel Model(AiModelRequest r) => new(r.Provider, r.Model.Trim(), r.PriceIn, r.PriceOut);

        async Task SaveAsync(string purpose, AiModel model)
        {
            var row = await db.AiModels.SingleOrDefaultAsync(m => m.Purpose == purpose, ct);
            if (row is null)
                db.AiModels.Add(row = new AiModelRow { Purpose = purpose, Provider = model.Provider, Model = model.Model });
            (row.Provider, row.Model, row.PriceIn, row.PriceOut) = (model.Provider, model.Model, model.PriceIn, model.PriceOut);
        }
    }

    // The same settings as a real question, because that is what some models refuse.
    private async Task TryChatAsync(AiModel model, AiConnection connection, CancellationToken ct)
    {
        using var client = clients.Provider(model, connection).CreateChatClient(connection, model.Model);
        var reply = await client.GetResponseAsync("Reply with the word OK.", new ChatOptions { Temperature = 0f, MaxOutputTokens = 20 }, ct);
        if (string.IsNullOrWhiteSpace(reply.Text))
            throw new AiNotConfiguredException("It gave an empty answer.");
    }

    private async Task TryEmbeddingsAsync(AiModel model, AiConnection connection, CancellationToken ct)
    {
        using var client = new FixedSizeEmbeddings(clients.Provider(model, connection).CreateEmbeddingGenerator(connection, model.Model));
        await client.GenerateVectorAsync("test", cancellationToken: ct);
    }

    private async Task<string?> TryAsync(Func<CancellationToken, Task> call, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(90));
        try
        {
            await call(limit.Token);
            return null;
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            log.LogWarning("AI settings were refused: {Type}, status {Status}", e.GetType().Name, AiErrors.StatusOf(e));
            return AiErrors.Explain(e) ?? (e is OperationCanceledException ? "It took too long to answer." : "It did not answer the way an AI service does.");
        }
    }

    private static string? CheckEndpoint(string? text, out string? endpoint)
    {
        endpoint = null;
        if (!Uri.TryCreate(text?.Trim(), UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.UserInfo.Length > 0 || uri.Query.Length > 0)
            return "Enter the address of the server, for example http://host.docker.internal:11434/v1";
        // Cloud machines answer on these addresses with their own passwords.
        if (IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) && (ip.IsIPv6LinkLocal || ip.MapToIPv4().GetAddressBytes() is [169, 254, ..]))
            return "This address can't be used.";
        endpoint = uri.ToString().TrimEnd('/');
        return null;
    }
}
