namespace DocQa.Application.Chats;

public enum ChatRole { None, Member, Owner }

/// <summary>The permission rules for chats, in one place.</summary>
public static class ChatAccess
{
    public static ChatRole RoleOf(string userId, string ownerId, bool isMember) =>
        !isMember ? ChatRole.None : userId == ownerId ? ChatRole.Owner : ChatRole.Member;

    public static bool CanView(ChatRole role) => role != ChatRole.None;

    // Upload, delete and manage members. An owner who loses the permission to create chats can only ask.
    public static bool CanManage(ChatRole role, bool canCreateChats) => role == ChatRole.Owner && canCreateChats;
}
