using System.Security.Cryptography;
using DocQa.Application.AI;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace DocQa.Infrastructure.AI;

/// <summary>
/// The settings an admin saved, or else those from the configuration. Read again every few seconds, so a change
/// reaches the app and the worker without a restart.
/// </summary>
public class AiSettingsStore(
    IDbContextFactory<DocQaDbContext> factory, IConfiguration configuration, IEnumerable<IAiProvider> providers,
    AiSecrets secrets, ILogger<AiSettingsStore> log) : IAiModels
{
    private static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(3);

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> _reported = new();
    private readonly SemaphoreSlim _reading = new(1);
    private volatile Read? _last;

    private record Read(AiSettings Settings, long At);

    public async ValueTask<AiSettings> GetAsync(CancellationToken ct)
    {
        if (Fresh() is { } settings)
            return settings;

        await _reading.WaitAsync(ct);
        try
        {
            if (Fresh() is { } read)
                return read;
            var loaded = await LoadAsync(ct);
            _last = new Read(loaded, Environment.TickCount64);
            return loaded;
        }
        finally
        {
            _reading.Release();
        }
    }

    public void Forget() => _last = null;

    public string? KeyFromServer(string provider) =>
        configuration[$"{provider}:ApiKey"] is { Length: > 0 } key ? key : null;

    public async ValueTask<string> EmbeddingModelAsync(CancellationToken ct) => (await GetAsync(ct)).Embeddings.Id;

    public async ValueTask<decimal> ChatCostAsync(long tokensIn, long tokensOut, CancellationToken ct) =>
        (await GetAsync(ct)).Chat.CostUsd(tokensIn, tokensOut);

    private AiSettings? Fresh() =>
        _last is { } last && Environment.TickCount64 - last.At < MaxAge.TotalMilliseconds ? last.Settings : null;

    private async Task<AiSettings> LoadAsync(CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var models = await db.AiModels.AsNoTracking().ToDictionaryAsync(m => m.Purpose, ct);
        var rows = await db.AiConnections.AsNoTracking().ToDictionaryAsync(c => c.Provider, ct);

        var connections = providers.ToDictionary(p => p.Name, p =>
        {
            var row = rows.GetValueOrDefault(p.Name);
            return new AiConnection(Unprotect(p.Name, row?.ProtectedKey) ?? (p.NeedsKey ? KeyFromServer(p.Name) : null), row?.Endpoint);
        });
        return new AiSettings(Model(AiModelRow.Chat, "Ai:Chat"), Model(AiModelRow.Embeddings, "Ai:Embeddings"), connections);

        AiModel Model(string purpose, string section)
        {
            if (models.TryGetValue(purpose, out var row))
                return new AiModel(row.Provider, row.Model, row.PriceIn, row.PriceOut);
            var provider = configuration[$"{section}:Provider"] ?? "";
            var model = configuration[$"{section}:Model"] ?? "";
            var price = ModelPrices.Find(provider, model) ?? (0, 0);
            return new AiModel(provider, model, price.In, price.Out);
        }
    }

    private string? Unprotect(string provider, string? stored)
    {
        if (stored is null)
            return null;
        try
        {
            return secrets.Unprotect(stored);
        }
        catch (CryptographicException)
        {
            if (_reported.TryAdd(stored, true))   // the settings are read every few seconds
                log.LogError("the stored {Provider} key can't be decrypted. Enter it again on the Settings page", provider);
            return null;
        }
    }
}
