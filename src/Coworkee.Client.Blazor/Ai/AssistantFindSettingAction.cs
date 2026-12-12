using System.ComponentModel.DataAnnotations;
using System.Reflection;
using System.Text.Json;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Settings;
using Microsoft.AspNetCore.Components.Authorization;

namespace Coworkee.Client.Blazor.Ai;

/// <summary>
/// <c>find_setting</c>: where a setting is: the typed app sections (<see cref="ClientAppConfiguration"/>), the setting definitions of the system and
/// tenant and the user's own settings (the Settings tab of the profile), with their page and anchor (<c>setting:&lt;tab&gt;:&lt;name&gt;</c>) for navigate
/// and highlight. Only settings on pages the user may open.
/// </summary>
internal sealed class AssistantFindSettingAction(
    IEnumerable<ClientAppConfiguration> sections, ICoworkeeApi api, AssistantPageCatalog catalog, CoworkeePages pages, AuthenticationStateProvider authentication, CoworkeeLocalizer l)
    : IAssistantClientAction
{
    private const int MaxSettings = 10;

    public string Name => "find_setting";

    public string Description =>
        "Finds where a setting is: label, group, scope (system, tenant, user: the user's own), the page it is on and its anchor. Open the page with navigate when the user asked to go "
        + "there, then highlight the anchor; to change the value use the setting's tool if there is one.";

    public bool Answers => true;

    public JsonElement Parameters { get; } = AssistantArguments.Schema(
        """{"type":"object","properties":{"text":{"type":"string","description":"Words of the setting's name, description or group"}},"required":["text"]}""");

    public async Task<AssistantActionResult> RunAsync(JsonElement arguments, CancellationToken cancellationToken)
    {
        var words = (AssistantArguments.String(arguments, "text") ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(10).ToList();
        var user = (await authentication.GetAuthenticationStateAsync()).User;
        // typed and system wide settings are edited only from the system organisation (the settings page shows their tabs only there)
        var system = !SystemTenant.IsOutside(user);
        var settingsPage = pages.Href("/admin/settings") ?? "/admin/settings";
        List<(SettingAnswer Setting, string Text)> found = [];
        if (system)
        {
            found.AddRange(sections.SelectMany(s => Properties(s.Type, string.Empty).Select(p =>
                (new SettingAnswer(p.Label, l[s.Title], "system", settingsPage, $"setting:{s.Section}:{p.Path}"), $"{p.Label} {p.Path} {l[s.Title]} {s.Section}"))));
        }

        foreach (var group in await DefinitionsAsync(false, cancellationToken))
        {
            var page = group.Page is { } own ? pages.Href(own) ?? own : settingsPage;
            foreach (var setting in group.Settings)
            {
                foreach (var scope in setting.Scopes.Where(s => s == SettingScope.Tenant || (s == SettingScope.Global && system)))
                {
                    var tab = scope == SettingScope.Global ? "system" : "tenant";
                    found.Add((new SettingAnswer(l[setting.DisplayName], l[group.DisplayName], tab, page, $"setting:{tab}:{setting.Name}"),
                        $"{l[setting.DisplayName]} {(setting.Description is { } d ? l[d] : null)} {l[group.DisplayName]} {setting.Name}"));
                }
            }
        }

        // the user's own settings, as the Settings tab of the profile shows them
        var mine = pages.Href("/profile/settings") ?? "/profile/settings";
        foreach (var group in await DefinitionsAsync(true, cancellationToken))
        {
            foreach (var setting in group.Settings.Where(s => s.Scopes.Contains(SettingScope.User) && !Pages.UserSettings.Hidden.Contains(s.Name)))
            {
                var label = l[Components.SettingsModel.Label(setting, SettingScope.User)];
                found.Add((new SettingAnswer(label, l[group.DisplayName], "user", mine, $"setting:user:{setting.Name}"),
                    $"{label} {(setting.Description is { } d ? l[d] : null)} {l[group.DisplayName]} {setting.Name}"));
            }
        }

        var allowed = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var settings = new List<SettingAnswer>();
        foreach (var (setting, _) in found
            .Select(f => (f.Setting, Score: words.Count(w => f.Text.Contains(w, StringComparison.CurrentCultureIgnoreCase))))
            .Where(f => f.Score > 0)
            .OrderByDescending(f => f.Score))
        {
            if (!allowed.TryGetValue(setting.Page, out var may))
            {
                allowed[setting.Page] = may = (await catalog.ResolveAsync(setting.Page, cancellationToken)).Status == AssistantPageStatus.Found;
            }

            if (may && settings.Count < MaxSettings)
            {
                settings.Add(setting);
            }
        }

        return new AssistantActionResult(true, l["Looked for settings: {0}", settings.Count], Answer: new { settings });
    }

    private async Task<IReadOnlyList<SettingGroupDto>> DefinitionsAsync(bool userScope, CancellationToken cancellationToken)
    {
        try
        {
            return await api.GetSettingDefinitionsAsync(userScope, cancellationToken);
        }
        catch (ApiException)
        {
            return [];
        }
    }

    // the editable leaves of a typed section with their property path, as the settings form names its fields
    private IEnumerable<(string Path, string Label)> Properties(Type type, string prefix, int depth = 0)
    {
        foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.CanRead && p.GetIndexParameters().Length == 0))
        {
            var path = prefix + property.Name;
            var nested = property.PropertyType.IsClass && property.PropertyType != typeof(string) && !typeof(System.Collections.IEnumerable).IsAssignableFrom(property.PropertyType);
            if (nested && depth < 3)
            {
                foreach (var child in Properties(property.PropertyType, path + ".", depth + 1))
                {
                    yield return child;
                }
            }
            else if (property.CanWrite)
            {
                yield return (path, l[property.GetCustomAttribute<DisplayAttribute>()?.GetName() ?? property.Name]);
            }
        }
    }

    private sealed record SettingAnswer(string Label, string Group, string Scope, string Page, string Anchor);
}
