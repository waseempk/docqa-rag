using DocQa.Api.Auth;
using DocQa.Api.Extensions;
using Microsoft.AspNetCore.DataProtection;
using DocQa.Api.Middleware;
using DocQa.Application.Rag;
using DocQa.Infrastructure.Chats;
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
builder.Services.AddUserAuth();
builder.Services.AddChats();
builder.Services.AddApiRateLimiting(builder.Configuration);

builder.Services.AddProblemDetails();   // errors come back as short JSON, not stack traces
builder.Services.AddControllers();

// In a container, keep the cookie keys on a volume.
if (builder.Configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keysPath));

var app = builder.Build();

app.UseExceptionHandler();

await app.Services.MigrateDatabaseAsync();
await app.SeedAdminAsync();

await app.Services.GetRequiredService<Ingestor>()
    .IngestFolderAsync(Path.Combine(app.Environment.ContentRootPath, "Data"));

// The built React files, present in the Docker image. They are public, so they come before the key check.
app.UseDefaultFiles();
app.UseStaticFiles();

app.UseMiddleware<ApiKeyMiddleware>(serviceKey, supportKey);
// A browser only sends a custom header from our own pages, which blocks forged requests from other sites.
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments("/api") && !HttpMethods.IsGet(ctx.Request.Method)
        && ctx.Request.Headers["X-Requested-With"] != "docqa")
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }
    await next();
});

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();

app.Run();
