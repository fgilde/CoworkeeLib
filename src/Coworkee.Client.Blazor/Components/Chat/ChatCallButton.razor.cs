using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.Localization;
using Coworkee.Contracts.Chat;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components.Chat;

/// <summary>
/// The call of a chat: <i>Join</i> while one runs (with how many are in it), the red receiver while this window is in it, otherwise start a call or
/// a video call, as far as the user may (<see cref="ChatCalls.AvailableAsync"/>). Follows <see cref="ChatCalls.Changed"/> live.
/// </summary>
public partial class ChatCallButton : IDisposable
{
    private bool _available;
    private bool _busy;

    [Inject] private ChatCalls Calls { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private CoworkeeLocalizer L { get; set; } = null!;

    [Parameter, EditorRequired] public ChatConversationDto Chat { get; set; } = null!;

    /// <summary>Icon only, without the video call (the head of a mini chat).</summary>
    [Parameter] public bool Compact { get; set; }

    private Size Size => Compact ? Size.Small : Size.Medium;

    private ChatCallDto? Running => Calls.Running(Chat.Id, Chat.Call);

    protected override async Task OnInitializedAsync()
    {
        Calls.Changed += Refresh;
        _available = await Calls.AvailableAsync();
    }

    public void Dispose() => Calls.Changed -= Refresh;

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    private async Task JoinAsync(bool video)
    {
        _busy = true;
        try
        {
            await ChatCalls.TryJoinAsync(Calls, Snackbar, L, Chat.Id, Chat.Name, video, !Chat.IsGroup);
        }
        finally
        {
            _busy = false;
        }
    }

    private Task LeaveAsync() => Calls.LeaveAsync();
}
