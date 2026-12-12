using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Monitoring;
using Coworkee.Contracts.Monitoring;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;
using MudBlazor;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// Every environment variable and secret of the deployment, for the administrators of the system tenant after a sign-in of the last 5 minutes.
/// Values live in this component only: at the end of the 5 minutes, or when the tab stayed hidden for more than a minute, it drops them and locks.
/// </summary>
public partial class EnvironmentVariables
{
    private static readonly TimeSpan HiddenLimit = TimeSpan.FromMinutes(1);

    private readonly Dictionary<(string Resource, string Name), string> _values = [];
    private readonly HashSet<(string Resource, string Name)> _revealed = [];
    private readonly HashSet<EnvironmentResourceKind> _kinds = [];
    private EnvironmentListingDto? _listing;
    private DateTimeOffset _lockAt;
    private DateTimeOffset? _hiddenSince;
    private ITimer? _timer;
    private IJSObjectReference? _hiddenWatch;
    private DotNetObjectReference<EnvironmentVariables>? _self;
    private string? _search;
    private string? _error;
    private bool _locked;
    private bool _forbidden;
    private bool _wrongClient;
    private bool _busy;

    // counts the locks: an answer that set out before the last one is dropped, it neither shows, nor reaches the clipboard, nor unlocks
    private int _generation;

    [Inject] private IEnvironmentApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private NavigationManager Navigation { get; set; } = null!;

    [Inject] private CoworkeeClientOptions Options { get; set; } = null!;

    [Inject] private IJSRuntime JS { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private IServiceProvider Services { get; set; } = null!;

    private TimeProvider Clock => Services.GetService<TimeProvider>() ?? TimeProvider.System;

    /// <summary>The navigation link: only the administrators of the system tenant (the role itself, no permission an administrator could grant).</summary>
    public static async Task<bool> VisibleAsync(IServiceProvider services) =>
        services.GetService<AuthenticationStateProvider>() is { } state && (await state.GetAuthenticationStateAsync()).User.IsInRole("admin");

    private TimeSpan Remaining => TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling((_lockAt - Clock.GetUtcNow()).TotalSeconds)));

    private string? Notice => _listing?.State switch
    {
        EnvironmentSourceState.ProcessOnly => _listing.DashboardUrl is null ? "Only this service is shown." : "The other resources of this app are in the Aspire dashboard.",
        EnvironmentSourceState.AzureOff => "Only this service is shown. Turn on EnvironmentView.Azure in the app host to see every container app of the deployment.",
        EnvironmentSourceState.AzureFailed => "The container apps could not be read. Check the role assignment of the API's identity.",
        _ => null,
    };

    private IReadOnlyList<(EnvironmentResourceDto Resource, IReadOnlyList<EnvironmentVariableDto> Variables)> VisibleResources =>
        _listing is null ? [] : [.. _listing.Resources
            .Where(r => _kinds.Count == 0 || _kinds.Contains(r.Kind))
            .Select(r => (r, (IReadOnlyList<EnvironmentVariableDto>)[.. r.Variables.Where(v => Matches(r, v))]))
            .Where(x => string.IsNullOrWhiteSpace(_search) || x.Item2.Count > 0)];

    protected override Task OnInitializedAsync() => LoadAsync();

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
        {
            return;
        }

        try
        {
            await using var module = await JS.InvokeAsync<IJSObjectReference>("import", "./_content/Coworkee.Client.Blazor/coworkee.js");
            _self = DotNetObjectReference.Create(this);
            _hiddenWatch = module is null ? null : await module.InvokeAsync<IJSObjectReference>("watchHidden", _self);
        }
        catch (JSException)
        {
            // ponytail: without the script the page still locks after the 5 minutes, only not for a hidden tab
        }
    }

    /// <summary>The tab was hidden or shown again (<c>visibilitychange</c>); hidden for more than a minute, the page locks.</summary>
    [JSInvokable]
    public Task HiddenChanged(bool hidden) => InvokeAsync(() =>
    {
        if (hidden)
        {
            _hiddenSince ??= Clock.GetUtcNow();
        }
        else if (_hiddenSince is { } since && Clock.GetUtcNow() - since > HiddenLimit)
        {
            Lock();
        }
        else
        {
            _hiddenSince = null;
        }

        StateHasChanged();
    });

    private async Task LoadAsync()
    {
        _busy = true;
        var generation = _generation;
        try
        {
            var listing = await Api.GetAsync();
            if (generation != _generation)
            {
                return;
            }

            _listing = listing;
            _locked = false;
            _lockAt = Clock.GetUtcNow().AddSeconds(_listing.SecondsLeft);
            _timer ??= Clock.CreateTimer(_ => _ = InvokeAsync(Tick), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        }
        catch (ApiException exception)
        {
            Refused(exception);
        }
        finally
        {
            _busy = false;
        }
    }

    private void Refused(ApiException exception)
    {
        if (exception.Status == 401)
        {
            Lock();
        }
        else if (exception.Status == 403)
        {
            Lock();
            _locked = false;
            _forbidden = true;
            _wrongClient = exception.Code == EnvironmentErrorCodes.WrongClient;
        }
        else
        {
            _error = exception.Message;
        }
    }

    // deadlines, not counted ticks: a throttled timer of a background tab still locks on time
    private void Tick()
    {
        var now = Clock.GetUtcNow();
        if (now >= _lockAt || (_hiddenSince is { } since && now - since > HiddenLimit))
        {
            Lock();
        }

        StateHasChanged();
    }

    private void Lock()
    {
        _generation++;
        _listing = null;
        _values.Clear();
        _revealed.Clear();
        _hiddenSince = null;
        _timer?.Dispose();
        _timer = null;
        _locked = true;
    }

    private void Unlock() =>
        Navigation.NavigateTo(Options.SignInHref(Navigation.ToBaseRelativePath(Navigation.Uri)) + "&prompt=login&max_age=0", forceLoad: true);

    private static (string, string) Key(EnvironmentResourceDto resource, EnvironmentVariableDto variable) => (resource.Name, variable.Name);

    /// <summary>What the value column shows: a plain value, a revealed secret; null keeps it masked.</summary>
    private string? Shown(EnvironmentResourceDto resource, EnvironmentVariableDto variable) =>
        !variable.Secret ? variable.Value ?? "" : _revealed.Contains(Key(resource, variable)) ? _values.GetValueOrDefault(Key(resource, variable)) : null;

    private bool Matches(EnvironmentResourceDto resource, EnvironmentVariableDto variable) =>
        string.IsNullOrWhiteSpace(_search) || Contains(resource.Name) || Contains(variable.Name) || (!variable.Secret && Contains(variable.Value));

    private bool Contains(string? text) => text?.Contains(_search!.Trim(), StringComparison.OrdinalIgnoreCase) == true;

    private void ToggleKind(EnvironmentResourceKind kind)
    {
        if (!_kinds.Remove(kind))
        {
            _kinds.Add(kind);
        }
    }

    private async Task ToggleAsync(EnvironmentResourceDto resource, EnvironmentVariableDto variable)
    {
        var key = Key(resource, variable);
        if (_revealed.Remove(key))
        {
            return;
        }

        if (!_values.ContainsKey(key) && await ReadAsync(resource, variable, EnvironmentValuePurposes.Reveal) is { } value)
        {
            _values[key] = value;
        }

        if (_values.ContainsKey(key))
        {
            _revealed.Add(key);
        }
    }

    // every copy of a secret is a read of its own: the security log shows each one
    private async Task CopyAsync(EnvironmentResourceDto resource, EnvironmentVariableDto variable)
    {
        var value = variable.Secret ? await ReadAsync(resource, variable, EnvironmentValuePurposes.Copy) : variable.Value ?? "";
        if (value is not null)
        {
            await WriteClipboardAsync(value);
        }
    }

    private async Task CopyEnvAsync(EnvironmentResourceDto resource)
    {
        var lines = new List<(string, string?, string?)>();
        foreach (var variable in resource.Variables)
        {
            if (variable.Source == EnvironmentValueSource.KeyVault)
            {
                lines.Add((variable.Name, null, variable.Value));
            }
            else if (!variable.Secret)
            {
                lines.Add((variable.Name, variable.Value, null));
            }
            else if (await ReadAsync(resource, variable, EnvironmentValuePurposes.Copy) is { } value)
            {
                lines.Add((variable.Name, value, null));
            }
            else
            {
                return;
            }
        }

        await WriteClipboardAsync(DotEnv.Format(lines));
    }

    private async Task<string?> ReadAsync(EnvironmentResourceDto resource, EnvironmentVariableDto variable, string purpose)
    {
        var generation = _generation;
        try
        {
            var value = (await Api.GetValueAsync(resource.Kind, resource.Name, variable.Name, purpose)).Value;
            return generation == _generation ? value : null;
        }
        catch (ApiException) when (generation != _generation)
        {
            return null;
        }
        catch (ApiException exception)
        {
            if (exception.Status is 401 or 403)
            {
                Refused(exception);
            }
            else
            {
                Snackbar.Add(exception.Message, Severity.Error);
            }

            return null;
        }
    }

    private async Task WriteClipboardAsync(string text)
    {
        try
        {
            await JS.InvokeVoidAsync("navigator.clipboard.writeText", text);
            Snackbar.Add(L["Copied"], Severity.Success);
        }
        catch (JSException)
        {
            // ponytail: no clipboard (insecure origin, denied permission) - reveal shows the value to select
        }
    }

    private static string IconOf(EnvironmentResourceKind kind) => kind switch
    {
        EnvironmentResourceKind.Project => Icons.Material.Outlined.Code,
        EnvironmentResourceKind.Job => Icons.Material.Outlined.PlayCircleOutline,
        _ => Icons.Material.Outlined.Inventory2,
    };

    private static string SourceText(EnvironmentValueSource source) => source == EnvironmentValueSource.KeyVault ? "Key Vault" : "Variable";

    public async ValueTask DisposeAsync()
    {
        _timer?.Dispose();
        if (_hiddenWatch is not null)
        {
            try
            {
                await _hiddenWatch.InvokeVoidAsync("stop");
                await _hiddenWatch.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
            }
        }

        _self?.Dispose();
        GC.SuppressFinalize(this);
    }
}
