using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components;
using Coworkee.Client.Blazor.Components.Data;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Navigation;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Pages;

/// <summary>
/// The API keys tab of the account page: the user's personal and publishable keys, a new one with its secret (a personal one shown once), and how
/// to connect MCP clients (anchor <c>#mcp</c>, the navigation entry MCP). The list follows keys created or revoked in another tab or by an
/// administrator (the user's realtime topic).
/// </summary>
public partial class ProfileApiKeys
{
    private IReadOnlyList<ApiKeyDto>? _keys;
    private CreatedApiKeyDto? _created;
    private McpOAuthDto? _oauth;
    private string? _scrollTo;
    private string _userTopic = string.Empty;

    [Inject] private IApiKeysApi Api { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private NavigationManager Nav { get; set; } = null!;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Inject] private CoworkeeClientOptions Options { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [CascadingParameter] private Task<AuthenticationState>? AuthenticationState { get; set; }

    // the web host forwards /mcp to the API, so clients use the address of the app
    private string McpUrl => Nav.BaseUri + "mcp";

    private string ServerName => new string([.. Options.AppTitle.ToLowerInvariant().Where(char.IsLetterOrDigit)]) is { Length: > 0 } name ? name : "app";

    private string McpConfig =>
        $$"""
        {
          "mcpServers": {
            "{{ServerName}}": {
              "type": "http",
              "url": "{{McpUrl}}",
              "headers": { "Authorization": "Bearer {{McpKey}}" }
            }
          }
        }
        """;

    private string ClaudeCode => $"claude mcp add --transport http {ServerName} {McpUrl} --header \"Authorization: Bearer {McpKey}\"";

    // the personal key just created, else where the user's key goes
    private string McpKey => _created is { Key.Kind: ApiKeyKind.Personal } created ? created.Secret : ApiKeyDefaults.Prefix + "…";

    // the columns of publishable keys and of address limits show only when a key has them
    private bool HasPublishable => _keys?.Any(k => k.Kind == ApiKeyKind.Publishable) == true;

    private bool HasRanges => _keys?.Any(k => k.AllowedIpRanges is { Count: > 0 }) == true;

    private bool HasGroups => _keys?.Any(k => k.GroupIds is { Count: > 0 }) == true;

    private IReadOnlyDictionary<Guid, string> _groupNames = new Dictionary<Guid, string>();

    [Inject] private ICoworkeeApi Identity { get; set; } = null!;

    // a group the user no longer sees (or, with ScopeAll, one away from the memberships) keeps its id
    private string GroupName(Guid id) => _groupNames.GetValueOrDefault(id) ?? L["unknown group"];

    private static string Listed(IReadOnlyList<string>? values, string none) => values is { Count: > 0 } ? string.Join('\n', values) : none;

    protected override async Task OnInitializedAsync()
    {
        var user = AuthenticationState is null ? null : (await AuthenticationState).User;
        _userTopic = user is not null && ClientUser.From(user).TryGetUserId(out var userId) ? RealtimeTopics.User(userId) : string.Empty;
        await Task.WhenAll(LoadAsync(), LoadOAuthAsync());
        // /profile/api-keys#mcp (the navigation entry MCP): the tab renders after the account page, the block moves once the keys are listed
        _scrollTo = PageSections.Requested(Nav, "mcp");
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (_scrollTo is { } id)
        {
            _scrollTo = null;
            await PageSections.ScrollAsync(JS, id);
        }
    }

    private async Task LoadAsync()
    {
        await Snackbar.RunAsync(async () => _keys = await Api.GetMineAsync());
        if (HasGroups)
        {
            try
            {
                var names = (await Identity.GetMyGroupsAsync()).ToDictionary(g => g.Id, g => g.Name);
                // with ScopeAll the user's list holds only memberships and the selection: the other groups of a key by name from the group list
                _groupNames = _keys!.Any(k => k.GroupIds?.Any(g => !names.ContainsKey(g)) == true) ? await VisibleFor.GroupNamesAsync(Identity) ?? names : names;
            }
            catch (ApiException)
            {
                // the ids stay unnamed
            }
        }
    }

    // an API without the auth server's administration (no endpoint) or without an auth server (null) shows no OAuth section
    private async Task LoadOAuthAsync()
    {
        try
        {
            _oauth = await Api.GetMcpOAuthAsync();
        }
        catch (ApiException)
        {
            _oauth = null;
        }
    }

    private async Task OAuthChangedAsync()
    {
        await LoadOAuthAsync();
        StateHasChanged();
    }

    // label, value (null: leave the field empty), test id; in the order ChatGPT asks for them
    private IEnumerable<(string Label, string? Value, string Test)> OAuthRows(McpOAuthDto oauth) =>
    [
        (L["MCP server URL"], McpUrl, "url"),
        (L["Client ID"], oauth.ClientId, "client-id"),
        (L["Client secret"], null, "client-secret"),
        (L["Token endpoint auth method"], "none", "auth-method"),
        (L["Authorization URL"], oauth.AuthorizationUrl, "authorization"),
        (L["Token URL"], oauth.TokenUrl, "token"),
        (L["Registration URL"], oauth.RegistrationUrl, "registration"),
        (L["Authorization server base URL"], oauth.Issuer, "issuer"),
        (L["Scopes"], string.Join(' ', oauth.Scopes), "scopes"),
        (L["OIDC configuration URL"], oauth.DiscoveryUrl, "discovery"),
        (L["OIDC user info endpoint"], oauth.UserInfoUrl, "userinfo"),
        (L["OIDC scopes"], string.Join(' ', oauth.OidcScopes), "oidc-scopes"),
    ];

    // ApiKey publishes on its owner's topic, which carries other events too
    private async Task UserChangedAsync(RealtimeEnvelope envelope)
    {
        if (EntityChangedPayload.From(envelope) is { EntityType: "ApiKey" })
        {
            await LoadAsync();
        }
    }

    private async Task CreateAsync()
    {
        var dialog = await Dialogs.ShowExAsync<ApiKeyDialog>(L["New API key"], EditDialogExtensions.Small());
        if (await dialog.Result is { Canceled: false, Data: CreatedApiKeyDto created })
        {
            _created = created;
            await LoadAsync();
        }
    }

    private async Task EditAsync(ApiKeyDto key)
    {
        var dialog = await Dialogs.ShowExAsync<ApiKeyDialog>(L["Edit API key"], new DialogParameters<ApiKeyDialog> { { d => d.Key, key } }, EditDialogExtensions.Small());
        if (await dialog.Result is { Canceled: false, Data: ApiKeyDto changed })
        {
            Snackbar.Add(L["{0} saved", changed.Name], Severity.Success);
            await LoadAsync();
        }
    }

    private async Task DeleteAsync(ApiKeyDto key)
    {
        if (await Dialogs.ConfirmAsync(L["Delete API key"], L["Delete the revoked key {0} for good? The audit log keeps that it existed.", key.Name], L["Delete"], L["Cancel"],
                Icons.Material.Outlined.DeleteForever)
            && await Snackbar.RunAsync(() => Api.DeleteAsync(key.Id), L["{0} deleted", key.Name]))
        {
            await LoadAsync();
        }
    }

    private async Task RevokeAsync(ApiKeyDto key)
    {
        if (await Dialogs.ConfirmAsync(L["Revoke API key"], L["Revoke {0}? Clients using it stop working at once.", key.Name], L["Revoke"], L["Cancel"], Icons.Material.Outlined.KeyOff)
            && await Snackbar.RunAsync(() => Api.RevokeAsync(key.Id), L["{0} revoked", key.Name]))
        {
            await LoadAsync();
        }
    }

    private async Task CopyAsync(string text)
    {
        try
        {
            await JS.InvokeVoidAsync("navigator.clipboard.writeText", text);
            Snackbar.Add(L["Copied"], Severity.Success);
        }
        catch (JSException)
        {
            // ponytail: no clipboard (insecure origin, denied permission) - the key stays selectable
        }
    }
}
