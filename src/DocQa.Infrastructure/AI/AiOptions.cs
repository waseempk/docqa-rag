using Microsoft.Extensions.Configuration;

namespace DocQa.Infrastructure.AI;

/// <summary>Bound from the "Ai" configuration section.</summary>
public class AiOptions
{
    public const string SectionName = "Ai";

    public AiModelOptions Chat { get; set; } = new();
    public AiModelOptions Embeddings { get; set; } = new();

    public static AiOptions From(IConfiguration configuration) => new()
    {
        Chat = AiModelOptions.From(configuration.GetSection($"{SectionName}:Chat")),
        Embeddings = AiModelOptions.From(configuration.GetSection($"{SectionName}:Embeddings"))
    };
}

/// <summary>Which provider and model to use for one capability (chat or embeddings).</summary>
public class AiModelOptions
{
    /// <summary>Provider name, e.g. "OpenAI". Must match an <see cref="IAiProvider.Name"/>.</summary>
    public string Provider { get; set; } = "";

    public string Model { get; set; } = "";

    /// <summary>
    /// Optional. If empty, falls back to the "{Provider}:ApiKey" setting (e.g. OpenAI:ApiKey in user secrets).
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>Optional custom endpoint (proxy, Azure, or any OpenAI-compatible server).</summary>
    public string? Endpoint { get; set; }

    public static AiModelOptions From(IConfigurationSection section) => new()
    {
        Provider = section["Provider"] ?? "",
        Model = section["Model"] ?? "",
        ApiKey = section["ApiKey"],
        Endpoint = section["Endpoint"]
    };
}
