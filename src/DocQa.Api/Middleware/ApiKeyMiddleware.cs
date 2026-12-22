using System.Security.Cryptography;
using System.Text;
using DocQa.Application.Agent;

namespace DocQa.Api.Middleware;

/// <summary>
/// API-key check on everything except /health. Constant-time comparison.
/// The key that matches also decides the caller's role, so a client can't claim a role it wasn't given.
/// </summary>
public class ApiKeyMiddleware(RequestDelegate next, string serviceKey, string supportKey)
{
    public const string RoleItemKey = "caller-role";

    public async Task InvokeAsync(HttpContext ctx)
    {
        if (ctx.Request.Path.StartsWithSegments("/health"))
        {
            await next(ctx);
            return;
        }

        var provided = ctx.Request.Headers["X-Api-Key"].ToString();

        CallerRole? role =
            Matches(provided, supportKey) ? CallerRole.SupportAgent :
            Matches(provided, serviceKey) ? CallerRole.Customer :
            null;

        if (role is null)
        {
            ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        ctx.Items[RoleItemKey] = role.Value;
        await next(ctx);
    }

    private static bool Matches(string provided, string expected) =>
        CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(provided), Encoding.UTF8.GetBytes(expected));
}