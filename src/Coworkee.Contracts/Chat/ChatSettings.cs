namespace Coworkee.Contracts.Chat;

public static class ChatSettings
{
    /// <summary>The largest attachment in megabytes.</summary>
    public const string MaxAttachmentMb = "Chat.MaxAttachmentMb";

    /// <summary>
    /// On, people find and add only those who share a group with them (a member of one of their groups; with <c>Groups.MembershipIncludesSubgroups</c>
    /// also the groups above and below); off (default), everyone active in the organisation.
    /// </summary>
    public const string PeopleOfMyGroupsOnly = "Chat.PeopleOfMyGroupsOnly";

    /// <summary>Calls in the chats (default on); they also need LiveKit configured on the server (<c>Coworkee:Chat:Calls</c>).</summary>
    public const string CallsEnabled = "Chat.CallsEnabled";
}
