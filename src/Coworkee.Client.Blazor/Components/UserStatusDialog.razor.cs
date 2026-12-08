using System.Globalization;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.People;
using Coworkee.Contracts.Realtime;
using Microsoft.AspNetCore.Components;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components;

/// <summary>Chooses the own status with a short text and when it ends by itself; after the end the automatic states apply again.</summary>
public partial class UserStatusDialog
{
    private const int TextLength = 100;

    private UserStatusSetupDto? _setup;
    private string _status = UserStatusKeys.Online;
    private string? _text;
    private Clear _clear;
    private TimeSpan? _at;

    /// <summary>When the status ends by itself.</summary>
    public enum Clear
    {
        Never,
        HalfHour,
        Hour,
        TwoHours,
        FourHours,
        Today,
        At,
    }

    [CascadingParameter] private IMudDialogInstance Dialog { get; set; } = null!;

    [Inject] private Presence Presence { get; set; } = null!;

    [Inject] private ISnackbar Snackbar { get; set; } = null!;

    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    private static bool AmPm => CultureInfo.CurrentCulture.DateTimeFormat.ShortTimePattern.Contains('t', StringComparison.Ordinal);

    protected override async Task OnInitializedAsync()
    {
        _setup = await Presence.SetupAsync();
        if (Presence.Mine is { } mine && mine.Chosen(DateTimeOffset.UtcNow) is { } chosen)
        {
            (_status, _text) = (chosen, mine.Text);
            if (mine.Until is { } until)
            {
                (_clear, _at) = (Clear.At, until.ToLocalTime().TimeOfDay);
            }
        }
        else
        {
            // a status with a text is mostly a busy one
            _status = _setup?.Statuses.FirstOrDefault()?.Key ?? UserStatusKeys.Online;
        }
    }

    private static IEnumerable<UserStatusView> Choices(UserStatusSetupDto setup) =>
    [
        UserStatusView.Online,
        .. setup.Statuses.Select(s => new UserStatusView(s.Key, s.Label, s.Color, s.Icon)),
        .. setup.AppearOffline ? [UserStatusMenuItems.AppearOffline] : Array.Empty<UserStatusView>(),
    ];

    public static string ClearLabel(Clear clear) => clear switch
    {
        Clear.Never => "Do not clear",
        Clear.HalfHour => "30 minutes",
        Clear.Hour => "1 hour",
        Clear.TwoHours => "2 hours",
        Clear.FourHours => "4 hours",
        Clear.Today => "Today",
        _ => "At a time",
    };

    /// <summary>When a status chosen at <paramref name="now"/> (local time) ends; a time of day already past means tomorrow.</summary>
    public static DateTimeOffset? Until(Clear clear, TimeSpan? at, DateTimeOffset now) => clear switch
    {
        Clear.HalfHour => now.AddMinutes(30),
        Clear.Hour => now.AddHours(1),
        Clear.TwoHours => now.AddHours(2),
        Clear.FourHours => now.AddHours(4),
        Clear.Today => new DateTimeOffset(now.Date.AddDays(1), now.Offset),
        Clear.At when at is { } time => new DateTimeOffset(now.Date + time, now.Offset) is var today && today > now ? today : today.AddDays(1),
        _ => null,
    };

    private async Task SaveAsync()
    {
        var online = _status == UserStatusKeys.Online;
        if (await Snackbar.RunAsync(() => Presence.SetAsync(online ? null : _status, online ? null : _text, online ? null : Until(_clear, _at, DateTimeOffset.Now))))
        {
            Dialog.Close();
        }
    }
}
