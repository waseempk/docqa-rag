using DocQa.Application.Chats;
using Microsoft.Extensions.DependencyInjection;

namespace DocQa.Infrastructure.Chats;

public static class ChatServiceCollectionExtensions
{
    public static IServiceCollection AddChats(this IServiceCollection services)
    {
        services.AddSingleton<ITextExtractor, TextExtractor>();
        services.AddHostedService<DocumentProcessor>();
        return services;
    }
}
