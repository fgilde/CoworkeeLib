using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.People;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;
using MudBlazor;
using MudBlazor.Extensions;

namespace Coworkee.Client.Blazor.Components;

/// <summary>Chooses the own status in the user menu (<see cref="CoworkeeUserMenu"/>); a text and an end go through <see cref="UserStatusDialog"/>.</summary>
public partial class UserStatusMenuItems : IDisposable
{
    /// <summary>"Appear offline" as a status of the menu: the empty circle of offline.</summary>
    public static readonly UserStatusView AppearOffline = UserStatusView.Offline with { Label = "Appear offline" };

    private UserStatusSetupDto? _setup;

    [Inject] private Presence Presence { get; set; } = null!;

    [Inject] private IDialogService Dialogs { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    protected override async Task OnInitializedAsync()
    {
        Presence.MineChanged += Refresh;
        _setup = await Presence.SetupAsync();
    }

    public void Dispose() => Presence.MineChanged -= Refresh;

    private void Refresh() => _ = InvokeAsync(StateHasChanged);

    /// <summary>The own status as the menu shows it: the chosen one, appear offline, else away or online.</summary>
    public static UserStatusView Current(UserStatusSetupDto setup, PresenceDto mine) =>
        mine.Chosen(DateTimeOffset.UtcNow) switch
        {
            UserStatusKeys.Offline => AppearOffline,
            { } key when setup.Statuses.FirstOrDefault(s => s.Key == key) is { } status => new UserStatusView(status.Key, status.Label, status.Color, status.Icon),
            _ => mine.Away && setup.Statuses.FirstOrDefault(s => s.Key == UserStatusKeys.Away) is { } away
                ? new UserStatusView(away.Key, away.Label, away.Color, away.Icon)
                : UserStatusView.Online,
        };

    /// <summary>The dot of a status (an empty circle for offline), <paramref name="size"/> pixels wide.</summary>
    public static string Dot(UserStatusView status, int size) =>
        $"display:inline-block;flex:none;width:{size}px;height:{size}px;border-radius:50%;"
        + (status.IsOffline ? "box-shadow:inset 0 0 0 2px var(--mud-palette-text-disabled)" : $"background:{status.Css}");

    private string Label(UserStatusView status) => L[status.Label];

    private string? Detail(PresenceDto mine)
    {
        if (mine.Chosen(DateTimeOffset.UtcNow) is null)
        {
            return null;
        }

        var parts = new List<string>();
        if (mine.Text is { Length: > 0 } text)
        {
            parts.Add(text);
        }

        if (mine.Until is { } until)
        {
            parts.Add(L["until {0}", UserAvatar.Until(until)]);
        }

        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    private Task SetAsync(string? status) => Snackbar.RunAsync(() => Presence.SetAsync(status));

    // not waiting for the dialog's result: the menu closes once its item's handler returned
    private Task EditAsync() => Dialogs.ShowExAsync<UserStatusDialog>(L["Set a status message"], new DialogParameters<UserStatusDialog>(), Data.EditDialogExtensions.Small());
}
