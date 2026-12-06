using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.Localization;
using Microsoft.AspNetCore.Components;

namespace Coworkee.Client.Blazor.Components.Chat;

/// <summary>
/// The stage of the call this window is in: a panel at the bottom corner, larger over the page or as a small bar, the people as tiles (video, else their
/// avatar; who speaks has a green frame, a muted microphone shows), shared screens first; microphone, camera, screen, devices and leave.
/// </summary>
public partial class ChatCallStage : IDisposable
{
    private readonly CancellationTokenSource _stop = new();
    private ElementReference _element;
    private StageMode _mode = StageMode.Normal;
    private IReadOnlyList<ChatCallDevice>? _devices;

    [Inject] private ChatCalls Calls { get; set; } = null!;

    [Inject] private ChatDock Dock { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public ChatCallSession Session { get; set; } = null!;

    private enum StageMode
    {
        Normal,
        Expanded,
        Minimized,
    }

    private IReadOnlyList<ChatCallPeer> People => Calls.Media?.Participants ?? [];

    private List<ChatCallPeer> Screens => [.. People.Where(p => p.Screen)];

    // the controls wait for the connection: before it, a click had nothing to switch
    private bool Connecting => Calls.Media is null;

    private bool Microphone => Calls.Media?.Microphone ?? true;

    private bool Camera => Calls.Media?.Camera ?? false;

    private bool Screen => Calls.Media?.Screen ?? false;

    private string Elapsed => Calls.Running(Session.ConversationId, null) is { } call ? ChatCallText.Duration(Max(DateTimeOffset.UtcNow - call.StartedAt)) : string.Empty;

    private static TimeSpan Max(TimeSpan span) => span < TimeSpan.Zero ? TimeSpan.Zero : TimeSpan.FromSeconds(Math.Floor(span.TotalSeconds));

    protected override void OnInitialized()
    {
        Calls.Changed += Refresh;
        _ = TickAsync();
    }

    public void Dispose()
    {
        Calls.Changed -= Refresh;
        _stop.Cancel();
    }

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    // the time of the call goes on every second
    private async Task TickAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            while (await timer.WaitForNextTickAsync(_stop.Token))
            {
                await InvokeAsync(StateHasChanged);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    protected override Task OnAfterRenderAsync(bool firstRender) => Calls.SyncAsync();

    private string NameOf(ChatCallPeer peer) => peer.Local ? L["You"] : peer.Name;

    private string KindName(string kind) => kind switch
    {
        "audioinput" => L["Microphone"],
        "videoinput" => L["Camera"],
        _ => L["Speaker"],
    };

    private void SetMode(StageMode mode) => _mode = mode;

    private Task OpenChatAsync()
    {
        if (_mode == StageMode.Expanded)
        {
            _mode = StageMode.Normal;
        }

        return Dock.OpenAsync(Session.ConversationId);
    }

    private async Task DevicesOpenedAsync(bool open)
    {
        if (open)
        {
            _devices = null;
            _devices = await Calls.DevicesAsync();
        }
    }

    private Task ToggleMicrophoneAsync() => Calls.SetAsync("microphone", !Microphone);

    private Task ToggleCameraAsync() => Calls.SetAsync("camera", !Camera);

    private Task ToggleScreenAsync() => Calls.SetAsync("screen", !Screen);

    private Task FullscreenAsync() => Calls.FullscreenAsync(_element, true);
}
