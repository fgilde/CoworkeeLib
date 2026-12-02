using Coworkee.AspNetCore;
using Coworkee.Contracts.ApiDocs;
using Coworkee.Contracts.Settings;

namespace Coworkee.Settings;

/// <summary>The setting behind <see cref="IApiDocsAccess"/>: Public opens the API docs to visitors who are not signed in.</summary>
internal sealed class DeveloperPortalSetting(ISettingProvider settings) : IApiDocsAccess
{
    public async Task<bool> IsPublicAsync(CancellationToken cancellationToken) =>
        await settings.GetAsync(DeveloperSettings.PortalAccess, cancellationToken) == DeveloperPortalAccess.Public;
}

/// <summary>Defined only on a host whose API docs are on (Development or Coworkee:OpenApi:Enabled): elsewhere it would change nothing.</summary>
internal sealed class DeveloperSettingDefinitions(ApiDocsOptions? docs = null) : ISettingDefinitionContributor
{
    public void Define(SettingDefinitionContext context)
    {
        if (docs is not { Enabled: true })
        {
            return;
        }

        context.Group("Developer", "API documentation")
            .Add(DeveloperSettings.PortalAccess, "Who may read the API documentation", SettingType.Choice, [SettingScope.Global], DeveloperPortalAccess.SignedIn,
                choices: [.. DeveloperPortalAccess.All],
                choiceLabels: new Dictionary<string, string> { [DeveloperPortalAccess.SignedIn] = "Signed in", [DeveloperPortalAccess.Public] = "Public" },
                description: "Signed in: users with the permission to view the API documentation. Public: everyone, also without signing in; trying requests out then needs an API key.");
    }
}
