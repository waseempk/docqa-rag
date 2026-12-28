using DocQa.Api.Extensions;
using DocQa.Api.Middleware;
using DocQa.Application.Rag;
using DocQa.Infrastructure.Data;
using DocQa.Infrastructure.AI;
using DocQa.Infrastructure.Rag;
using DocQa.Infrastructure.Agent;     

var builder = WebApplication.CreateBuilder(args);

var serviceKey = builder.Configuration["Api:Key"]
    ?? throw new InvalidOperationException("Set Api:Key in user secrets.");
var supportKey = builder.Configuration["Api:SupportKey"]
    ?? throw new InvalidOperationException("Set Api:SupportKey in user secrets.");
if (supportKey == serviceKey)
    throw new InvalidOperationException("Api:SupportKey must be different from Api:Key.");

builder.Services.AddAi(builder.Configuration);
builder.Services.AddRag(builder.Configuration);
builder.Services.AddAgent();
builder.Services.AddApiRateLimiting(builder.Configuration);

builder.Services.AddProblemDetails();   // errors come back as short JSON, not stack traces
builder.Services.AddControllers();

var app = builder.Build();

app.UseExceptionHandler();

await app.Services.MigrateDatabaseAsync();

await app.Services.GetRequiredService<Ingestor>()
    .IngestFolderAsync(Path.Combine(app.Environment.ContentRootPath, "Data"));

app.UseMiddleware<ApiKeyMiddleware>(serviceKey, supportKey);
app.UseRateLimiter();

app.MapControllers();

app.Run();
