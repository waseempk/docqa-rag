using System.Globalization;
using DocQa.Application.Rag;
using DocQa.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DocQa.Infrastructure.Rag;

public static class RagServiceCollectionExtensions
{
    public static IServiceCollection AddRag(this IServiceCollection services, IConfiguration configuration)
    {
        // Chunking: required.
        var chunking = new ChunkingOptions
        {
            Size = ReadInt(configuration, $"{ChunkingOptions.SectionName}:Size"),
            Overlap = ReadInt(configuration, $"{ChunkingOptions.SectionName}:Overlap")
        };
        chunking.Validate();

        // Retrieval and pricing: optional, the defaults on RagOptions apply when a key is missing.
        var rag = new RagOptions();
        rag.TopK = ReadInt(configuration, $"{RagOptions.SectionName}:TopK", rag.TopK);
        rag.MinScore = ReadFloat(configuration, $"{RagOptions.SectionName}:MinScore", rag.MinScore);
        rag.MaxOutputTokens = ReadInt(configuration, $"{RagOptions.SectionName}:MaxOutputTokens", rag.MaxOutputTokens);
        rag.PriceInPerMillion = ReadDecimal(configuration, $"{RagOptions.SectionName}:PriceInPerMillion", rag.PriceInPerMillion);
        rag.PriceOutPerMillion = ReadDecimal(configuration, $"{RagOptions.SectionName}:PriceOutPerMillion", rag.PriceOutPerMillion);
        rag.Validate();

        services.AddSingleton(chunking);
        services.AddSingleton(rag);
        var connectionString = configuration.GetConnectionString("Postgres")
            ?? throw new InvalidOperationException("Set ConnectionStrings:Postgres in user secrets.");
        services.AddDbContextFactory<DocQaDbContext>(o => o.UseNpgsql(connectionString, npgsql => npgsql.UseVector()));
        services.AddSingleton<IVectorStore, PgVectorStore>();
        services.AddSingleton<Ingestor>();
        services.AddSingleton<Retriever>();
        services.AddSingleton<RagService>();
        return services;
    }

    private static int ReadInt(IConfiguration configuration, string key, int? fallback = null) =>
        Read(configuration, key, fallback, (string s, out int v) => int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v));

    private static float ReadFloat(IConfiguration configuration, string key, float fallback) =>
        Read(configuration, key, fallback, (string s, out float v) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v));

    private static decimal ReadDecimal(IConfiguration configuration, string key, decimal fallback) =>
        Read(configuration, key, fallback, (string s, out decimal v) => decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v));

    private delegate bool TryParse<T>(string text, out T value);

    private static T Read<T>(IConfiguration configuration, string key, T? fallback, TryParse<T> tryParse)
        where T : struct
    {
        var text = configuration[key];
        if (string.IsNullOrWhiteSpace(text))
            return fallback ?? throw new InvalidOperationException($"Set {key} in appsettings.json.");

        return tryParse(text, out var value)
            ? value
            : throw new InvalidOperationException($"{key} must be a number, but it is '{text}'.");
    }
}
