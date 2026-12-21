using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using System.Threading.RateLimiting;
using Microsoft.Extensions.DependencyInjection;

namespace DocQa.Api.Extensions;

public static class RateLimitPolicies
{
    public const string Ask = "ask";
}

public static class RateLimitingExtensions
{
    public static IServiceCollection AddApiRateLimiting(this IServiceCollection services, IConfiguration configuration) =>
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            o.AddFixedWindowLimiter(RateLimitPolicies.Ask, w =>
            {
                w.PermitLimit = Convert.ToInt32(configuration["RateLimit:AskPerMinute"]); 
                w.Window = TimeSpan.FromMinutes(1);
                w.QueueLimit = 0;
            });
        });
}
