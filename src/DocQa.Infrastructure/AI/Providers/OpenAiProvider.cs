using Microsoft.Extensions.AI;
using OpenAI;

namespace DocQa.Infrastructure.AI.Providers;

public class OpenAiProvider : IAiProvider
{
    public string Name => "OpenAI";

    public IChatClient CreateChatClient(AiModelOptions options, string apiKey) =>
        CreateClient(options, apiKey).GetChatClient(options.Model).AsIChatClient();

    public IEmbeddingGenerator<string, Embedding<float>> CreateEmbeddingGenerator(AiModelOptions options, string apiKey) =>
        CreateClient(options, apiKey).GetEmbeddingClient(options.Model).AsIEmbeddingGenerator();

    private static OpenAIClient CreateClient(AiModelOptions options, string apiKey)
    {
        var clientOptions = new OpenAIClientOptions();
        if (!string.IsNullOrWhiteSpace(options.Endpoint))
            clientOptions.Endpoint = new Uri(options.Endpoint);

        return new OpenAIClient(new System.ClientModel.ApiKeyCredential(apiKey), clientOptions);
    }
}
