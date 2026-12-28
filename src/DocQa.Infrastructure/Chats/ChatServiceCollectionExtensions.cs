using DocQa.Application.Chats;
using Microsoft.Extensions.DependencyInjection;

namespace DocQa.Infrastructure.Chats;

public static class ChatServiceCollectionExtensions
{
    public static IServiceCollection AddChats(this IServiceCollection services)
    {
        services.AddSingleton<ITextExtractor, TextExtractor>();
        services.AddSingleton<IChatSearch, PgChatSearch>();
        services.AddSingleton<ChatAnswerer>();
        services.AddHostedService<DocumentProcessor>();
        return services;
    }
}
