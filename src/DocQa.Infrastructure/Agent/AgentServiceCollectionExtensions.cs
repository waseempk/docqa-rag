using DocQa.Application.Agent;
using Microsoft.Extensions.DependencyInjection;

namespace DocQa.Infrastructure.Agent;

public static class AgentServiceCollectionExtensions
{
    public static IServiceCollection AddAgent(this IServiceCollection services)
    {
        services.AddSingleton<ITicketStore, InMemoryTicketStore>();        
        services.AddSingleton<AgentTools>();
        services.AddSingleton<AgentService>();
        return services;
    }
}