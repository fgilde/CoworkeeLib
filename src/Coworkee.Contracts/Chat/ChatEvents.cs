namespace Coworkee.Contracts.Chat;

public static class ChatEvents
{
    /// <summary>
    /// Sent on the topic "user:{id}" of every member with a <see cref="ChatMessageDto"/> when a message arrives, changes, is deleted or gets a reaction.
    /// Mentions of records are not resolved in it (<see cref="ChatMessageDto.HasEntityMentions"/>): load the message to see them with the reader's rights.
    /// </summary>
    public const string Message = "chat.message";

    /// <summary>Sent on the topic "user:{id}" of every member with a <see cref="ChatReadDto"/>: unread counts and read marks follow in every tab.</summary>
    public const string Read = "chat.read";

    /// <summary>Sent on the topic "user:{id}" of the other members with a <see cref="ChatTypingDto"/> while someone writes.</summary>
    public const string Typing = "chat.typing";

    /// <summary>Sent on the topic "user:{id}" of every member, old and new, with a <see cref="ChatConversationDto"/> when name or members change.</summary>
    public const string Conversation = "chat.conversation";

    /// <summary>
    /// Sent on the topic "user:{id}" of the user alone with a <see cref="ChatHiddenDto"/> when he took a chat off his list: his other tabs drop it and close it.
    /// When it comes back he gets a <see cref="Message"/> (someone wrote or mentioned him) or a <see cref="Conversation"/> (he opened it again).
    /// </summary>
    public const string Hidden = "chat.hidden";

    /// <summary>
    /// Sent on the topic "user:{id}" of every member with a <see cref="ChatAiStateDto"/> while the assistant answers a message that mentions it:
    /// first without text (thinking), then with the text so far, at the end with <see cref="ChatAiStateDto.Done"/>.
    /// </summary>
    public const string Ai = "chat.ai";

    /// <summary>
    /// Sent on the topic "user:{id}" of every member with a <see cref="ChatCallDto"/> when a call starts, someone joins, leaves or declines, and when it
    /// ends (<see cref="ChatCallDto.EndedAt"/> set). Members of a hidden chat get it too: a call rings also there.
    /// </summary>
    public const string Call = "chat.call";
}
