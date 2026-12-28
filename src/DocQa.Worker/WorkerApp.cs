using DocQa.Infrastructure.AI;
using DocQa.Infrastructure.Data;
using DocQa.Infrastructure.Rag;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace DocQa.Worker;

/// <summary>
/// No argument: embeds files until stopped.
/// "migrate": updates the database and exits.
/// "extract": reads one file for the worker. See <see cref="IsolatedExtractor"/>.
/// </summary>
public static class WorkerApp
{
    public static async Task<int> Main(string[] args)
    {
        if (args is ["extract", var extension])
            return ExtractCommand.Run(extension);

        var builder = CreateBuilder(args);

        if (args is ["migrate"])
        {
            var app = builder.Configuration.GetConnectionString("Postgres")
                ?? throw new InvalidOperationException("Set ConnectionStrings:Postgres.");
            await DatabaseSetup.RunAsync(builder.Configuration.GetConnectionString("PostgresAdmin") ?? app, app);
            Console.WriteLine("The database is up to date.");
            return 0;
        }

        builder.Services.AddIngestion(builder.Configuration);
        await builder.Build().RunAsync();
        return 0;
    }

    private static HostApplicationBuilder CreateBuilder(string[] args) =>
        Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory   // where appsettings.json and Data are copied
        });

    public static IServiceCollection AddIngestion(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddAi(UsageSource.Documents);
        services.AddRag(configuration);
        services.AddSingleton<IsolatedExtractor>();
        services.AddSingleton(configuration.GetSection("Figures").Get<FigureOptions>() ?? new FigureOptions());
        services.AddSingleton<FigureDescriber>();
        services.AddHostedService<SampleDocuments>();
        services.AddHostedService<DocumentProcessor>();
        return services;
    }
}
