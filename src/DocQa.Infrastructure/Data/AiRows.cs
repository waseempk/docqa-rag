namespace DocQa.Infrastructure.Data;

/// <summary>A provider set up by an admin.</summary>
public class AiConnectionRow
{
    public required string Provider { get; set; }
    public string? ProtectedKey { get; set; }   // encrypted, see AiSecrets
    public string? Endpoint { get; set; }
}

/// <summary>Which model does what. No row: the one from appsettings.json.</summary>
public class AiModelRow
{
    public const string Chat = "chat";
    public const string Embeddings = "embeddings";

    public required string Purpose { get; set; }
    public required string Provider { get; set; }
    public required string Model { get; set; }
    public decimal PriceIn { get; set; }
    public decimal PriceOut { get; set; }
}

/// <summary>One call to a model. The cost is fixed when the call is made, so a new price doesn't change the past.</summary>
public class AiUsageRow
{
    public long Id { get; set; }
    public DateTimeOffset At { get; set; }
    public required string Source { get; set; }
    public Guid? ChatId { get; set; }   // no link, so the cost of a deleted chat still counts
    public required string Provider { get; set; }
    public required string Model { get; set; }
    public long InputTokens { get; set; }
    public long OutputTokens { get; set; }
    public decimal CostUsd { get; set; }
}
