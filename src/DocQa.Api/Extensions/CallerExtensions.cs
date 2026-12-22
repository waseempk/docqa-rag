using DocQa.Api.Middleware;
using DocQa.Application.Agent;

namespace DocQa.Api.Extensions;

public static class CallerExtensions
{
    // Default to the least privileged role if nothing was set.
    public static CallerRole GetCallerRole(this HttpContext ctx) =>
        ctx.Items[ApiKeyMiddleware.RoleItemKey] is CallerRole role ? role : CallerRole.Customer;
}