using Microsoft.AspNetCore.Identity;

namespace DocQa.Infrastructure.Data;

/// <summary>A person who signs in. Password hashing and lockout come from ASP.NET Core Identity.</summary>
public class AppUser : IdentityUser
{
    public required string DisplayName { get; set; }
    public bool IsAdmin { get; set; }
    public bool CanCreateChats { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Set when an admin chooses the password, so only the user knows the one that lasts.</summary>
    public bool MustChangePassword { get; set; }
}
