using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Settings;

namespace Coworkee.AuthServer.Clients;

internal sealed class ClientSettingDefinitions : ISettingDefinitionContributor
{
    public void Define(SettingDefinitionContext context) =>
        context.Group("Clients", "Applications")
            .Add(ClientSettings.DynamicRegistration, "MCP clients may register themselves", SettingType.Bool, [SettingScope.Global], "true",
                description: "Dynamic client registration (RFC 7591) for ChatGPT, Claude and other MCP clients, where the app allows it (Coworkee:Auth:DynamicRegistration). Registered clients ask each user's consent.");
}
