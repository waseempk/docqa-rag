using System.Security.Claims;
using System.Threading.RateLimiting;
using DocQa.Api.Extensions;
using DocQa.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace DocQa.Api.Auth;

public static class Policies
{
    public const string Admin = "admin";
    public const string CreateChats = "create-chats";
    public const string SignedIn = "signed-in";   // also while a new password is still required
    public const string Login = "login";
    public const string Chat = "chat";
}

public static class Claims
{
    public const string Admin = "docqa:admin";
    public const string CreateChats = "docqa:create-chats";
    public const string MustChangePassword = "docqa:must-change-password";
}

/// <summary>Puts the user's permissions into the signed-in identity.</summary>
public class AppClaimsFactory(UserManager<AppUser> users, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<AppUser>(users, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        if (user.IsAdmin) identity.AddClaim(new Claim(Claims.Admin, "true"));
        if (user.CanCreateChats) identity.AddClaim(new Claim(Claims.CreateChats, "true"));
        if (user.MustChangePassword) identity.AddClaim(new Claim(Claims.MustChangePassword, "true"));
        return identity;
    }
}

public static class AuthSetup
{
    public static IServiceCollection AddUserAuth(this IServiceCollection services, IConfiguration configuration)
    {
        var loginsPerMinute = configuration.GetValue("RateLimit:LoginPerMinute", 10);

        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddIdentityCookies();

        services.AddIdentityCore<AppUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = 12;   // length matters more than symbol rules
                o.Password.RequireDigit = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireNonAlphanumeric = false;
            })
            .AddEntityFrameworkStores<DocQaDbContext>()
            .AddSignInManager()
            .AddClaimsPrincipalFactory<AppClaimsFactory>();
        services.AddSingleton<LoginThrottle>();

        // Check the database on every request, so a disabled user or a removed permission takes effect at once.
        services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.Zero);

        services.ConfigureApplicationCookie(o =>
        {
            o.Cookie.Name = "docqa";
            o.Cookie.HttpOnly = true;                       // scripts can't read it
            o.Cookie.SameSite = SameSiteMode.Strict;        // other sites can't send it
            if (HttpsSetup.IsBehindProxy(configuration))
                o.Cookie.SecurePolicy = CookieSecurePolicy.Always;   // never sent over plain HTTP
            o.ExpireTimeSpan = TimeSpan.FromHours(8);
            // This is an API: answer with a status code, don't redirect to a login page.
            o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
            o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
        });

        services.AddAuthorizationBuilder()
            // What a plain [Authorize] means: signed in, with a password only the user knows.
            .SetDefaultPolicy(Allowed(p => p))
            .AddPolicy(Policies.Admin, Allowed(p => p.RequireClaim(Claims.Admin)))
            .AddPolicy(Policies.CreateChats, Allowed(p => p.RequireAssertion(c => c.User.HasClaim(x => x.Type is Claims.CreateChats or Claims.Admin))))
            .AddPolicy(Policies.SignedIn, p => p.RequireAuthenticatedUser());

        // Slows down password guessing, per client address.
        services.AddRateLimiter(o => o.AddPolicy(Policies.Login, http => RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = loginsPerMinute, Window = TimeSpan.FromMinutes(1) })));

        // Each question costs money, so limit them per signed-in user.
        services.AddRateLimiter(o => o.AddPolicy(Policies.Chat, http => RateLimitPartition.GetFixedWindowLimiter(
            http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "anonymous",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) })));

        return services;
    }

    private static AuthorizationPolicy Allowed(Func<AuthorizationPolicyBuilder, AuthorizationPolicyBuilder> more) =>
        more(new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireAssertion(c => !c.User.HasClaim(x => x.Type == Claims.MustChangePassword)))
        .Build();

    /// <summary>Creates the first admin from configuration, only if there is no admin yet.</summary>
    public static async Task SeedAdminAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        if (users.Users.Any(u => u.IsAdmin))
            return;

        var email = app.Configuration["Admin:Email"];
        var password = app.Configuration["Admin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            app.Logger.LogWarning("No admin exists. Set Admin:Email and Admin:Password, then restart.");
            return;
        }

        var admin = new AppUser { UserName = email, Email = email, DisplayName = "Admin", IsAdmin = true, CanCreateChats = true };
        var result = await users.CreateAsync(admin, password);
        if (!result.Succeeded)
            throw new InvalidOperationException("Could not create the admin: " + string.Join(" ", result.Errors.Select(e => e.Description)));
    }
}
