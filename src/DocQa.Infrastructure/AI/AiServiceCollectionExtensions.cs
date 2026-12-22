using DocQa.Infrastructure.AI.Providers;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace DocQa.Infrastructure.AI;

public static class AiServiceCollectionExtensions
{
    // An agent that keeps calling tools has to stop. Each round is one model call plus its tool calls.
    private const int MaxToolRounds = 5;

    // To support another vendor, implement IAiProvider and add it here.
    private static readonly IAiProvider[] Providers =
    [
        new OpenAiProvider()
    ];

    public static IServiceCollection AddAi(this IServiceCollection services, IConfiguration configuration)
    {
        var options = AiOptions.From(configuration);

        var chat = Resolve(options.Chat, nameof(AiOptions.Chat), configuration);
        var embeddings = Resolve(options.Embeddings, nameof(AiOptions.Embeddings), configuration);

        // The rest of the app depends on these two interfaces, not on any vendor.
        services.AddSingleton<IChatClient>(_ =>
            new ChatClientBuilder(chat.Provider.CreateChatClient(options.Chat, chat.ApiKey))
                .UseFunctionInvocation(configure: c => c.MaximumIterationsPerRequest = MaxToolRounds)
                .Use(inner => new ResilientChatClient(inner))   // each model call is retried on its own
                .Build());
        services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(_ =>
            embeddings.Provider.CreateEmbeddingGenerator(options.Embeddings, embeddings.ApiKey));

        return services;
    }

    private static (IAiProvider Provider, string ApiKey) Resolve(
        AiModelOptions model, string section, IConfiguration configuration)
    {
        if (string.IsNullOrWhiteSpace(model.Provider) || string.IsNullOrWhiteSpace(model.Model))
            throw new InvalidOperationException($"Set {AiOptions.SectionName}:{section}:Provider and :Model.");

        var provider = Providers.FirstOrDefault(p =>
                string.Equals(p.Name, model.Provider, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException(
                $"Unknown AI provider '{model.Provider}' in {AiOptions.SectionName}:{section}. " +
                $"Supported: {string.Join(", ", Providers.Select(p => p.Name))}.");

        var apiKey = !string.IsNullOrWhiteSpace(model.ApiKey)
            ? model.ApiKey
            : configuration[$"{provider.Name}:ApiKey"]
                ?? throw new InvalidOperationException(
                    $"Set {AiOptions.SectionName}:{section}:ApiKey or {provider.Name}:ApiKey in user secrets.");

        return (provider, apiKey);
    }
}
