using Coworkee.Contracts.Chat;
using Coworkee.Contracts.Settings;
using Coworkee.Settings;

namespace Coworkee.Chat;

internal sealed class ChatSettingDefinitions : ISettingDefinitionContributor
{
    public void Define(SettingDefinitionContext context) =>
        context.Group("Chat", "Chat")
            .Add(ChatSettings.MaxAttachmentMb, "Largest chat attachment (MB)", SettingType.Int, [SettingScope.Global], ChatLimits.DefaultAttachmentMb.ToString(System.Globalization.CultureInfo.InvariantCulture),
                visibleToClient: true, description: "Files above this size cannot be sent in the chat.")
            .Add(ChatSettings.PeopleOfMyGroupsOnly, "Chat only with people of my groups", SettingType.Bool, [SettingScope.Global, SettingScope.Tenant], "false",
                description: "On, people find and add only those who share a group with them (with sub-groups when memberships include them); off, everyone of the tenant. Existing chats stay.")
            .Add(ChatSettings.CallsEnabled, "Calls in chats", SettingType.Bool, [SettingScope.Global, SettingScope.Tenant], "true",
                description: "Off, nobody starts or joins audio and video calls; calls need LiveKit configured on the server (Coworkee:Chat:Calls) as well.");
}
