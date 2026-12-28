using System.ComponentModel.DataAnnotations;

namespace DocQa.Api.Contracts;

public record LoginRequest([Required] string Email, [Required] string Password);

public record UserDto(string Id, string Email, string DisplayName, bool IsAdmin, bool CanCreateChats, bool IsActive);

public record CreateUserRequest(
    [Required, EmailAddress, StringLength(256)] string Email,
    [Required, StringLength(100)] string DisplayName,
    [Required, StringLength(100, MinimumLength = 12)] string Password,
    bool IsAdmin,
    bool CanCreateChats);

/// <summary>Password is optional: leave it empty to keep the current one.</summary>
public record UpdateUserRequest(
    [Required, StringLength(100)] string DisplayName,
    bool IsAdmin,
    bool CanCreateChats,
    bool IsActive,
    [StringLength(100, MinimumLength = 12)] string? Password);
