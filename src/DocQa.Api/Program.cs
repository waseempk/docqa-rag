using DocQa.Api;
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
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var serviceKey = RequiredKey("Api:Key");
var supportKey = RequiredKey("Api:SupportKey");
if (supportKey == serviceKey)
    throw new InvalidOperationException("Api:SupportKey must be different from Api:Key.");

builder.Services.AddAi(UsageSource.Programs);
builder.Services.AddRag(builder.Configuration);
builder.Services.AddAgent();
builder.Services.AddUserAuth(builder.Configuration);
builder.Services.AddChats();
builder.Services.AddSingleton(builder.Configuration.GetSection("Limits").Get<LimitOptions>() ?? new LimitOptions());
builder.Services.AddScoped<Limits>();
builder.Services.AddScoped<UserAccounts>();
builder.Services.AddScoped<DocumentLibrary>();
builder.Services.AddScoped<ChatOwnership>();
builder.Services.AddScoped<AuditLog>();
builder.Services.AddScoped<AiAdministration>();
builder.Services.AddApiRateLimiting(builder.Configuration);

builder.Services.AddProblemDetails();   // errors come back as short JSON, not stack traces
builder.Services.AddControllers();

// In a container, keep the cookie keys on a volume.
if (builder.Configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
    builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keysPath));

builder.WebHost.ConfigureKestrel(o => o.AddServerHeader = false);

var app = builder.Build();

app.UseProxyAndHttps();   // first, so everything after it sees the visitor's real address
app.UseSecurityHeaders();
app.UseExceptionHandler();

// DocQa.Worker updates the database and embeds files. This process only checks and serves.
await app.Services.GetRequiredService<IDbContextFactory<DocQaDbContext>>().RequireUpToDateAsync();
await app.SeedAdminAsync();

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

// An empty key would match a request that sends no key at all, so missing and empty are both refused.
string RequiredKey(string name) =>
    builder.Configuration[name] is { Length: >= 16 } key
        ? key
        : throw new InvalidOperationException($"Set {name} to at least 16 characters.");
