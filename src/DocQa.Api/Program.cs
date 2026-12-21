using DocQa.Api.Extensions;
using DocQa.Api.Middleware;
using DocQa.Application.Rag;
using DocQa.Infrastructure.AI;
using DocQa.Infrastructure.Rag;

var builder = WebApplication.CreateBuilder(args);

var serviceKey = builder.Configuration["Api:Key"]
    ?? throw new InvalidOperationException("Set Api:Key in user secrets.");

builder.Services.AddAi(builder.Configuration);
builder.Services.AddRag(builder.Configuration);
builder.Services.AddApiRateLimiting(builder.Configuration);

builder.Services.AddProblemDetails();   // errors come back as short JSON, not stack traces
builder.Services.AddControllers();

var app = builder.Build();

app.UseExceptionHandler();

await app.Services.GetRequiredService<Ingestor>()
    .IngestFolderAsync(Path.Combine(app.Environment.ContentRootPath, "Data"));

app.UseMiddleware<ApiKeyMiddleware>(serviceKey);
app.UseRateLimiter();

app.MapControllers();

app.Run();
