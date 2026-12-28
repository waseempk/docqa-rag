using Microsoft.AspNetCore.HttpOverrides;

namespace DocQa.Api.Extensions;

/// <summary>
/// For a real deployment a proxy handles HTTPS in front of the app. Set Proxy:Network to the proxy's network, for
/// example 172.30.0.0/24. Then the app trusts what that proxy says about the visitor's address, and requires HTTPS.
/// </summary>
public static class HttpsSetup
{
    public static bool IsBehindProxy(IConfiguration configuration) => !string.IsNullOrWhiteSpace(configuration["Proxy:Network"]);

    public static void UseProxyAndHttps(this WebApplication app)
    {
        if (!IsBehindProxy(app.Configuration))
            return;

        var options = new ForwardedHeadersOptions
        {
            ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
        };
        // Only this network. Anyone else could invent an address and get around the sign-in limits.
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
        options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(app.Configuration["Proxy:Network"]!));

        app.UseForwardedHeaders(options);
        app.UseHsts();
    }

    public static void UseSecurityHeaders(this WebApplication app) => app.Use(async (ctx, next) =>
    {
        var headers = ctx.Response.Headers;
        // Scripts, styles and requests only from this site, and no other site may show the app in a frame.
        headers.ContentSecurityPolicy =
            "default-src 'self'; img-src 'self' data:; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";
        headers.XContentTypeOptions = "nosniff";
        headers.XFrameOptions = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        if (ctx.Request.Path.StartsWithSegments("/api"))
            headers.CacheControl = "no-store";   // answers and documents don't stay in a shared browser
        await next();
    });
}
