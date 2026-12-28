using System.ClientModel;
using Microsoft.Extensions.AI;
using OpenAI;

namespace DocQa.Infrastructure.AI.Providers;

public class OpenAiProvider : IAiProvider
{
    public const string ProviderName = "OpenAI";

    public string Name => ProviderName;
    public bool NeedsKey => true;
    public bool HasEmbeddings => true;
    public TimeSpan Timeout => TimeSpan.FromSeconds(30);

    public IChatClient CreateChatClient(AiConnection connection, string model)
    {
        var client = OpenAiClients.Create(connection.ApiKey!, null).GetChatClient(model).AsIChatClient();

        // Newer models think before they answer. They take no temperature, and the thinking counts as output.
        return model.StartsWith("gpt-4", StringComparison.Ordinal) || model.StartsWith("gpt-3.5", StringComparison.Ordinal)
            ? client
            : client.AsBuilder().ConfigureOptions(ThinkingModels.Adjust).Build();
    }

    public IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(AiConnection connection, string model)
    {
        var client = OpenAiClients.Create(connection.ApiKey!, null).GetEmbeddingClient(model);
        return model.StartsWith("text-embedding-3", StringComparison.Ordinal)
            ? client.AsIEmbeddingGenerator(Data.DocQaDbContext.EmbeddingSize)
            : client.AsIEmbeddingGenerator();
    }

    public Task<IReadOnlyList<string>> ListModelsAsync(AiConnection connection, CancellationToken ct) =>
        OpenAiClients.ListModelsAsync(connection.ApiKey!, null, ct);
}

/// <summary>Any server with an OpenAI-compatible API, such as Ollama, LM Studio, vLLM or llama.cpp.</summary>
public class LocalProvider : IAiProvider
{
    public const string ProviderName = "Local";

    public string Name => ProviderName;
    public bool NeedsKey => false;
    public bool HasEmbeddings => true;
    public TimeSpan Timeout => TimeSpan.FromMinutes(3);

    public IChatClient CreateChatClient(AiConnection connection, string model) =>
        OpenAiClients.Create(connection.ApiKey, connection.Endpoint).GetChatClient(model).AsIChatClient()
            .AsBuilder().ConfigureOptions(o => o.MaxOutputTokens += ThinkingModels.Headroom).Build();   // it may be a thinking model

    public IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(AiConnection connection, string model) =>
        OpenAiClients.Create(connection.ApiKey, connection.Endpoint).GetEmbeddingClient(model).AsIEmbeddingGenerator();

    public Task<IReadOnlyList<string>> ListModelsAsync(AiConnection connection, CancellationToken ct) =>
        OpenAiClients.ListModelsAsync(connection.ApiKey, connection.Endpoint, ct);
}

internal static class OpenAiClients
{
    public static OpenAIClient Create(string? apiKey, string? endpoint)
    {
        var options = new OpenAIClientOptions { NetworkTimeout = TimeSpan.FromMinutes(4) };   // our own limits are shorter
        if (endpoint is not null)
            options.Endpoint = new Uri(endpoint);
        return new OpenAIClient(new ApiKeyCredential(string.IsNullOrEmpty(apiKey) ? "none" : apiKey), options);
    }

    public static async Task<IReadOnlyList<string>> ListModelsAsync(string? apiKey, string? endpoint, CancellationToken ct) =>
        (await Create(apiKey, endpoint).GetOpenAIModelClient().GetModelsAsync(ct)).Value.Select(m => m.Id).ToList();
}

internal static class ThinkingModels
{
    /// <summary>Thinking is part of the output limit, so without this a short limit leaves no room for the answer.</summary>
    public const int Headroom = 4000;

    public static void Adjust(ChatOptions options)
    {
        options.Temperature = null;
        options.MaxOutputTokens += Headroom;
        if (options.Tools is not { Count: > 0 })
            options.Reasoning = new ReasoningOptions { Effort = ReasoningEffort.Low };   // the answer is in the passages, not hard to find
    }
}
