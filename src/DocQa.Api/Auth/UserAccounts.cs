using System.Security.Claims;
using DocQa.Infrastructure.Data;
using Microsoft.AspNetCore.Identity;

namespace DocQa.Api.Auth;

/// <summary>Creates users, for the Users page and for "New user" in a chat.</summary>
public class UserAccounts(UserManager<AppUser> users, AuditLog audit)
{
    /// <summary>The new user, or the reason it didn't work.</summary>
    public async Task<(AppUser? User, Refusal? Refusal)> CreateAsync(
        ClaimsPrincipal actor, string email, string displayName, string password, bool isAdmin, bool canCreateChats)
    {
        if (await users.FindByEmailAsync(email) is not null)
            return (null, new("There is already a user with that email. If you can't find them in the list, an admin has disabled them.", 409));

        var user = new AppUser
        {
            UserName = email,
            Email = email,
            DisplayName = displayName.Trim(),
            IsAdmin = isAdmin,
            CanCreateChats = canCreateChats,
            MustChangePassword = true
        };

        var result = await users.CreateAsync(user, password);
        if (!result.Succeeded)
            return (null, new(ReasonOf(result)));

        await audit.WriteAsync(actor, $"created user ({Access(user)})", user.Email);
        return (user, null);
    }

    public static string ReasonOf(IdentityResult result) => string.Join(" ", result.Errors.Select(e => e.Description).Distinct());

    public static string Access(AppUser u) => string.Join(", ",
        new[] { u.IsActive ? "active" : "disabled", u.IsAdmin ? "admin" : null, u.CanCreateChats ? "can create chats" : "chat only" }
            .Where(x => x is not null));
}
