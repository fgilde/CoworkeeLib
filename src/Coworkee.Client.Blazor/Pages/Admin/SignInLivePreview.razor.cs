using System.Text.Json;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Theming;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Pages.Admin;

/// <summary>
/// The real account pages of the auth server with a design that is not saved yet, beside the design editor: sign in, registration, forgot password or
/// sign-in providers only, as desktop or phone, light, dark or as the design sets it. A change reaches the frame after a short pause, so typing does not
/// reload it at every key.
/// </summary>
public partial class SignInLivePreview : IDisposable
{
    internal const string Desktop = "desktop";
    internal const string Phone = "phone";

    private string? _page;
    private string _device = Desktop;
    private string _mode = string.Empty;
    private string? _json;
    private string? _src;
    private CancellationTokenSource? _pending;
    private bool _disposed;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    /// <summary>The design to show, already the one the page renders (the default design with the look of the chosen one).</summary>
    [Parameter, EditorRequired] public SignInDesign Design { get; set; } = null!;

    /// <summary>The page shown first: login, register, forgot or external.</summary>
    [Parameter] public string Page { get; set; } = "login";

    /// <summary>Whether visitors may register; when not, the registration tab says so (and still shows the page).</summary>
    [Parameter] public bool RegistrationOpen { get; set; }

    /// <summary>How long the frame waits after a change before it reloads.</summary>
    [Parameter] public TimeSpan Pause { get; set; } = TimeSpan.FromMilliseconds(400);

    private string CurrentPage => _page ?? Page;

    private string FrameStyle => _device == Phone ? "width:390px;height:780px" : "width:100%;height:720px";

    /// <summary>The address of the preview: the web app sends the frame on to the auth server's preview of <paramref name="page"/>.</summary>
    internal static string Address(string design, string? page, string? mode) =>
        "/bff/sign-in-preview?design=" + Uri.EscapeDataString(design) + (page is { Length: > 0 } ? "&page=" + Uri.EscapeDataString(page) : null)
        + (mode is "light" or "dark" ? "&mode=" + mode : null);

    protected override void OnParametersSet()
    {
        var json = JsonSerializer.Serialize(Design, JsonSerializerOptions.Web);
        if (json == _json)
        {
            return;
        }

        _json = json;
        if (_src is null)
        {
            Show();
        }
        else
        {
            _ = ShowAfterPauseAsync();
        }
    }

    private async Task ShowAfterPauseAsync()
    {
        _pending?.Cancel();
        _pending?.Dispose();
        var pending = _pending = new CancellationTokenSource();
        try
        {
            await Task.Delay(Pause, pending.Token);
        }
        catch (TaskCanceledException)
        {
            return;
        }

        // the pause may end after the editor closed
        if (_disposed)
        {
            return;
        }

        await InvokeAsync(() =>
        {
            if (!_disposed)
            {
                Show();
                StateHasChanged();
            }
        });
    }

    private void Show()
    {
        _src = Address(_json!, CurrentPage, _mode);
    }

    private Task SetPageAsync(string page)
    {
        _page = page;
        Show();
        return Task.CompletedTask;
    }

    private Task SetModeAsync(string mode)
    {
        _mode = mode;
        Show();
        return Task.CompletedTask;
    }

    private void SetDevice(string device) => _device = device;

    private Task OpenLargeAsync() => Dialogs.ShowExAsync<SignInPreviewDialog>(L["Sign-in page"],
        new DialogParameters<SignInPreviewDialog> { { d => d.Design, _json! }, { d => d.Page, CurrentPage }, { d => d.Mode, _mode } },
        Coworkee.Client.Blazor.Dialogs.CoworkeeDialogOptions.For(Coworkee.Client.Blazor.Dialogs.DialogPart.Fullscreen));

    public void Dispose()
    {
        _disposed = true;
        _pending?.Cancel();
        _pending?.Dispose();
    }
}
