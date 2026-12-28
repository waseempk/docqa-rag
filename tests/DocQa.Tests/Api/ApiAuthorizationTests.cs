using System.Reflection;
using DocQa.Api.Auth;
using DocQa.Api.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DocQa.Tests.Api;

public class ApiAuthorizationTests
{
    // /api skips the API-key check, so a controller there without [Authorize] would be open to anyone.
    [Fact]
    public void Every_api_controller_requires_sign_in()
    {
        var apiControllers = typeof(AuthController).Assembly.GetTypes()
            .Where(t => t.GetCustomAttribute<RouteAttribute>()?.Template.StartsWith("api/") == true)
            .ToList();

        Assert.NotEmpty(apiControllers);
        Assert.All(apiControllers, t => Assert.NotNull(t.GetCustomAttribute<AuthorizeAttribute>()));
    }

    [Fact]
    public void User_management_is_admin_only() =>
        Assert.Equal(Policies.Admin, typeof(UsersController).GetCustomAttribute<AuthorizeAttribute>()!.Policy);
}
