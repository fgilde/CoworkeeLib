using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Net;
using Coworkee.Contracts.Widgets;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components;

/// <summary>
/// Creates an API key: personal, or publishable with the sites it works on (with <see cref="ApiKeyPermissions.CreatePublishable"/>); a name, an expiry,
/// optional allowed IP ranges and the permissions, picked from the user's own (for a publishable key only those it may carry). Closes with the
/// <see cref="CreatedApiKeyDto"/>.
/// </summary>
public partial class ApiKeyDialog
{
    private static readonly int[] Lifetimes = [7, 30, 90, 180, 365];

    private readonly HashSet<string> _selected = new(StringComparer.Ordinal);
    private IReadOnlyList<PermissionGroupDto>? _groups;
    private string? _name;
    private string? _description;
    private int _days = 90;
    private bool _busy;
    private ApiKeyKind _kind = ApiKeyKind.Personal;
    private string? _origins;
    private string? _ranges;

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private IApiKeysApi Api { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    // the first line that is no site or no range, for the field's error
    private string? InvalidOrigin => Lines(_origins).FirstOrDefault(line => WidgetOrigin.Normalize(line) is null);

    private string? InvalidRange => Lines(_ranges).FirstOrDefault(line => !IpRange.TryParse(line, out _));

    private bool CanCreate => !_busy && _groups is not null && !string.IsNullOrWhiteSpace(_name) && _selected.Count > 0 && InvalidRange is null
        && (_kind == ApiKeyKind.Personal || (InvalidOrigin is null && Lines(_origins).Count > 0));

    protected override Task OnInitializedAsync() => LoadScopesAsync();

    private Task LoadScopesAsync() => Snackbar.RunAsync(async () =>
    {
        var kind = _kind;
        var groups = await Api.GetScopesAsync(kind);
        // switched again meanwhile: the answer for the other kind would offer its permissions
        if (kind == _kind)
        {
            _groups = groups;
        }
    });

    // a publishable key offers fewer permissions: the choice starts over
    private async Task ChangeKindAsync(ApiKeyKind kind)
    {
        if (kind == _kind)
        {
            return;
        }

        _kind = kind;
        _groups = null;
        _selected.Clear();
        await LoadScopesAsync();
    }

    private void Toggle(string permission, bool on)
    {
        if (on)
        {
            _selected.Add(permission);
        }
        else
        {
            _selected.Remove(permission);
        }
    }

    private void ToggleGroup(PermissionGroupDto group, bool on)
    {
        foreach (var permission in group.Permissions)
        {
            Toggle(permission.Name, on);
        }
    }

    private void Cancel() => Dialog.Cancel();

    private async Task CreateAsync()
    {
        _busy = true;
        CreatedApiKeyDto? created = null;
        var scopes = _groups!.SelectMany(g => g.Permissions).Select(p => p.Name).Where(_selected.Contains).ToList();
        var origins = _kind == ApiKeyKind.Publishable ? Lines(_origins).Select(line => WidgetOrigin.Normalize(line)!).Distinct().ToList() : null;
        var ranges = Lines(_ranges).Select(line => IpRange.Parse(line).ToString()).Distinct().ToList();
        await Snackbar.RunAsync(async () => created = await Api.CreateAsync(
            new CreateApiKeyRequest(_name!.Trim(), _description, DateTimeOffset.UtcNow.AddDays(_days), scopes, _kind, origins, ranges)));
        _busy = false;
        if (created is not null)
        {
            Dialog.Close(DialogResult.Ok(created));
        }
    }

    private static List<string> Lines(string? text) => [.. (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
}
