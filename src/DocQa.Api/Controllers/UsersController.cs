using DocQa.Api.Auth;
using DocQa.Api.Contracts;
using DocQa.Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DocQa.Api.Controllers;

[ApiController]
[Route("api/admin/users")]
[Authorize(Policy = Policies.Admin)]
public class UsersController(UserManager<AppUser> users, AuditLog audit) : ControllerBase
{
    internal static UserDto ToDto(AppUser u) =>
        new(u.Id, u.Email!, u.DisplayName, u.IsAdmin, u.CanCreateChats, u.IsActive, u.MustChangePassword);

    [HttpGet]
    public async Task<IEnumerable<UserDto>> List(CancellationToken ct) =>
        (await users.Users.AsNoTracking().OrderBy(u => u.DisplayName).ToListAsync(ct)).Select(ToDto);

    [HttpPost]
    public async Task<IActionResult> Create(CreateUserRequest request)
    {
        var user = new AppUser
        {
            UserName = request.Email,
            Email = request.Email,
            DisplayName = request.DisplayName.Trim(),
            IsAdmin = request.IsAdmin,
            CanCreateChats = request.CanCreateChats,
            MustChangePassword = true
        };

        var result = await users.CreateAsync(user, request.Password);
        if (!result.Succeeded)
            return Failed(result);

        await audit.WriteAsync(User, $"created user ({Access(user)})", user.Email!);
        return Ok(ToDto(user));
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Update(string id, UpdateUserRequest request)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null)
            return NotFound();

        // Stops an admin locking everyone out.
        if (id == users.GetUserId(User) && (!request.IsAdmin || !request.IsActive))
            return Problem("You can't remove your own admin access or disable yourself.", statusCode: 400);

        if (!string.IsNullOrEmpty(request.Password))
        {
            var token = await users.GeneratePasswordResetTokenAsync(user);
            var reset = await users.ResetPasswordAsync(user, token, request.Password);
            if (!reset.Succeeded)
                return Failed(reset);
            user.MustChangePassword = id != users.GetUserId(User);
            await audit.WriteAsync(User, "reset password", user.Email!);
        }

        var permissionsChanged = user.IsAdmin != request.IsAdmin
            || user.CanCreateChats != request.CanCreateChats
            || user.IsActive != request.IsActive;

        user.DisplayName = request.DisplayName.Trim();
        user.IsAdmin = request.IsAdmin;
        user.CanCreateChats = request.CanCreateChats;
        user.IsActive = request.IsActive;

        var result = await users.UpdateAsync(user);
        if (!result.Succeeded)
            return Failed(result);

        // A new stamp ends the user's existing sessions.
        if (permissionsChanged && id != users.GetUserId(User))
            await users.UpdateSecurityStampAsync(user);
        if (permissionsChanged)
            await audit.WriteAsync(User, $"changed access to: {Access(user)}", user.Email!);

        return Ok(ToDto(user));
    }

    private static string Access(AppUser u) => string.Join(", ",
        new[] { u.IsActive ? "active" : "disabled", u.IsAdmin ? "admin" : null, u.CanCreateChats ? "can create chats" : "chat only" }
            .Where(x => x is not null));

    private ObjectResult Failed(IdentityResult result) =>
        Problem(string.Join(" ", result.Errors.Select(e => e.Description).Distinct()), statusCode: 400);
}
