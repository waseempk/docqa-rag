using System.ComponentModel.DataAnnotations;

namespace DocQa.Api.Contracts;

/// <summary>A stored key never leaves the server. KeyHint is its last four characters.</summary>
public record AiConnectionDto(string Provider, bool HasKey, string? KeyHint, bool KeyFromServer, string? Endpoint, bool IsReady, bool InUse, bool HasEmbeddings);
public record AiModelDto(string Provider, string Model, decimal PriceIn, decimal PriceOut);
public record AiSettingsDto(IReadOnlyList<AiConnectionDto> Connections, AiModelDto Chat, AiModelDto Embeddings, int DocumentsToRefresh);
public record AiModelOption(string Id, decimal? PriceIn, decimal? PriceOut);

public record AiConnectionRequest([MaxLength(500)] string? ApiKey, [MaxLength(300)] string? Endpoint);

public record AiModelRequest(
    [Required, MaxLength(30)] string Provider,
    [Required, MaxLength(200)] string Model,
    [Range(0, 10000)] decimal PriceIn,
    [Range(0, 10000)] decimal PriceOut);

public record AiModelsRequest([Required] AiModelRequest Chat, [Required] AiModelRequest Embeddings);

/// <summary>What one chat, or another source, used of one model in one hour or on one day.</summary>
public record UsageRowDto(string Bucket, string Key, string Provider, string Model, int Calls, long InputTokens, long OutputTokens, decimal CostUsd);
public record UsageDto(bool Hourly, DateTimeOffset? Since, IReadOnlyDictionary<string, string> Names, IReadOnlyList<UsageRowDto> Rows);
