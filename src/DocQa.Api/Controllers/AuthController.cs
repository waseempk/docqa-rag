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
[Authorize(Policy = Policies.SignedIn)]
public class AuthController(SignInManager<AppUser> signIn, UserManager<AppUser> users, LoginThrottle throttle) : ControllerBase
{
    private static string? _someHash;

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(Policies.Login)]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        if (throttle.IsBlocked(HttpContext, request.Email))
            return TooManyAttempts();

        var user = await users.FindByEmailAsync(request.Email);

        // Checking a password is slow on purpose. Do the same work when there is no account to check,
        // or the quick reply would reveal that the email is unknown.
        bool correct;
        if (user is { IsActive: true })
            correct = await users.CheckPasswordAsync(user, request.Password);
        else
        {
            var nobody = new AppUser { DisplayName = "" };
            _someHash ??= users.PasswordHasher.HashPassword(nobody, Guid.NewGuid().ToString());
            users.PasswordHasher.VerifyHashedPassword(nobody, _someHash, request.Password);
            correct = false;
        }

        if (!correct)
        {
            throttle.RecordFailure(HttpContext, request.Email);
            return Problem("Email or password is incorrect.", statusCode: StatusCodes.Status401Unauthorized);
        }

        await signIn.SignInAsync(user!, isPersistent: false);
        return Ok(UsersController.ToDto(user!));
    }

    [HttpPost("password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request)
    {
        if (await users.GetUserAsync(User) is not { } user)
            return Unauthorized();
        if (throttle.IsBlocked(HttpContext, user.Email!))
            return TooManyAttempts();
        if (request.NewPassword == request.CurrentPassword)
            return Problem("Choose a password you haven't been using.", statusCode: 400);

        var result = await users.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            if (result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch)))
                throttle.RecordFailure(HttpContext, user.Email!);
            return Problem(string.Join(" ", result.Errors.Select(e => e.Description)), statusCode: 400);
        }

        user.MustChangePassword = false;
        await users.UpdateAsync(user);

        // Changing the password ends every other session. This keeps the current one.
        await signIn.RefreshSignInAsync(user);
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

    private ObjectResult TooManyAttempts() =>
        Problem("Too many wrong passwords. Wait five minutes and try again.", statusCode: StatusCodes.Status429TooManyRequests);
}
