namespace Coworkee.Contracts.Chat;

public static class ChatNotificationTypes
{
    public const string Mention = "chat.mention";

    /// <summary>A call nobody answered, to the members who were rung.</summary>
    public const string MissedCall = "chat.missed_call";
}
