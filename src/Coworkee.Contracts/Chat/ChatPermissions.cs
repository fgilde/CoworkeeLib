namespace Coworkee.Contracts.Chat;

public static class ChatPermissions
{
    public const string GroupName = "Chat";
    public const string Use = "Chat.Use";

    /// <summary>Create free group chats with a name and people of one's choice (implies <see cref="Use"/>).</summary>
    public const string CreateGroups = "Chat.Groups.Create";

    /// <summary>Start and join audio and video calls in one's chats (implies <see cref="Use"/>).</summary>
    public const string Calls = "Chat.Calls";
}
