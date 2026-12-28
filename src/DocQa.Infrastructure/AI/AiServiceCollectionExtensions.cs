using DocQa.Application.AI;
using DocQa.Infrastructure.AI.Providers;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace DocQa.Infrastructure.AI;

public static class AiServiceCollectionExtensions
{
    // An agent that keeps calling tools has to stop. Each round is one model call plus its tool calls.
    private const int MaxToolRounds = 5;

    /// <param name="source">What usage is recorded under when a call doesn't say where it comes from.</param>
    public static IServiceCollection AddAi(this IServiceCollection services, UsageSource source)
    {
        // To support another vendor, implement IAiProvider and add it here.
        services.AddSingleton<IAiProvider, OpenAiProvider>();
        services.AddSingleton<IAiProvider, AnthropicProvider>();
        services.AddSingleton<IAiProvider, LocalProvider>();

        services.AddSingleton<AiSecrets>();
        services.AddSingleton<AiSettingsStore>();
        services.AddSingleton<IAiModels>(s => s.GetRequiredService<AiSettingsStore>());
        services.AddSingleton(source);
        services.AddSingleton<UsageRecorder>();
        services.AddSingleton<AiClients>();

        // The rest of the app depends on these two interfaces, not on any vendor.
        services.AddSingleton<IChatClient>(s => new ChatClientBuilder(new CurrentChatClient(s.GetRequiredService<AiClients>()))
            .UseFunctionInvocation(configure: c => c.MaximumIterationsPerRequest = MaxToolRounds)
            .Build());
        services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>, CurrentEmbeddings>();
        return services;
    }
}
