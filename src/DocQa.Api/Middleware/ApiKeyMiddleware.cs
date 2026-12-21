using System.Security.Cryptography;
using System.Text;

namespace DocQa.Api.Middleware;

/// <summary>API-key check on everything except /health. Constant-time comparison.</summary>
public class ApiKeyMiddleware(RequestDelegate next, string serviceKey)
{
    public async Task InvokeAsync(HttpContext ctx)
    {
        if (ctx.Request.Path.StartsWithSegments("/health"))
        {
            await next(ctx);
            return;
        }

        var provided = ctx.Request.Headers["X-Api-Key"].ToString();
        var ok = CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(provided), Encoding.UTF8.GetBytes(serviceKey));

        if (!ok)
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        await next(ctx);
    }
}
