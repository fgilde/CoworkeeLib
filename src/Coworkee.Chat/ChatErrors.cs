using Coworkee.Core.Results;

namespace Coworkee.Chat;

internal static class ChatErrors
{
    public static readonly Error UnknownPerson = Error.NotFound("chat.unknown_person", "There is no such person in the tenant.");
    public static readonly Error UnknownGroup = Error.NotFound("chat.unknown_group", "There is no such group of yours.");
    public static readonly Error NotFound = Error.NotFound("chat.not_found", "There is no such chat.");
    public static readonly Error MessageNotFound = Error.NotFound("chat.message_not_found", "There is no such message.");
    public static readonly Error NotYours = Error.Forbidden("chat.not_yours", "Only the sender changes or deletes a message.");
    public static readonly Error NotYourAnswer = Error.Forbidden("chat.not_your_answer", "Only the one who asked and the owners of the chat delete an answer of the assistant.");
    public static readonly Error NotOwner = Error.Forbidden("chat.not_owner", "Only an admin of the group chat renames it and adds or removes people.");
    public static readonly Error NotAGroup = Error.Validation("chat.not_a_group", "A direct chat has no name and keeps its two people.");
    public static readonly Error FollowsGroup = Error.Validation("chat.follows_group", "The chat of a group takes its name and people from the group.");
    public static readonly Error LeaveInstead = Error.Validation("chat.leave_instead", "A free group chat is left, not hidden.");
    public static readonly Error LastOwner = Error.Validation("chat.last_owner", "A group chat keeps at least one admin.");
    public static readonly Error TooManyMembers = Error.Validation("chat.too_many_members", "A group chat has at most 100 people.");
    public static readonly Error Empty = Error.Validation("chat.empty", "Write something or attach a file.");
    public static readonly Error TooLarge = Error.Validation("chat.too_large", "The file is larger than allowed.");
    public static readonly Error Rejected = Error.Validation("chat.rejected", "The file was rejected by the virus scan.");
    public static readonly Error CallsOff = Error.Forbidden("chat.calls_off", "Calls are switched off.");
    public static readonly Error CallBusy = Error.Conflict("chat.call_busy", "The call is changing right now. Please try again.");
    public static readonly Error InvalidName = Error.Validation("chat.invalid_name", "The file name is not valid.");
}
