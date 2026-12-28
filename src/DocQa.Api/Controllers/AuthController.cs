using DocQa.Api.Auth;
using DocQa.Api.Contracts;
using DocQa.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace DocQa.Api.Controllers;

[ApiController]
[Route("api/auth")]
[Authorize]
public class AuthController(SignInManager<AppUser> signIn, UserManager<AppUser> users) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(Policies.Login)]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var user = await users.FindByEmailAsync(request.Email);

        // Same answer for unknown email, wrong password, disabled and locked, so accounts can't be discovered.
        if (user is null || !user.IsActive ||
            !(await signIn.PasswordSignInAsync(user, request.Password, isPersistent: false, lockoutOnFailure: true)).Succeeded)
            return Problem("Email or password is incorrect.", statusCode: StatusCodes.Status401Unauthorized);

        return Ok(UsersController.ToDto(user));
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return NoContent();
    }

    [HttpGet("me")]
    public async Task<IActionResult> Me() =>
        await users.GetUserAsync(User) is { } user ? Ok(UsersController.ToDto(user)) : Unauthorized();
}
