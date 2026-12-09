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

    private static string Listed(IReadOnlyList<string>? values, string none) => values is { Count: > 0 } ? string.Join('\n', values) : none;

    protected override async Task OnInitializedAsync()
    {
        var user = AuthenticationState is null ? null : (await AuthenticationState).User;
        _userTopic = user is not null && ClientUser.From(user).TryGetUserId(out var userId) ? RealtimeTopics.User(userId) : string.Empty;
        await LoadAsync();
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

    private Task LoadAsync() => Snackbar.RunAsync(async () => _keys = await Api.GetMineAsync());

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
