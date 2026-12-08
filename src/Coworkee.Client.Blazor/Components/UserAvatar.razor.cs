using System.Globalization;
using Coworkee.Client.Blazor.Chat;
using Coworkee.Client.Blazor.People;
using Coworkee.Client.Blazor.Security;
using Coworkee.Client.Blazor.Theming;
using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Theming;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;

namespace Coworkee.Client.Blazor.Components;

/// <summary>
/// The picture of a user; without an uploaded one their Gravatar (setting <see cref="ThemeSettings.Gravatar"/>), else the initials; updates when the user changes it.
/// </summary>
public partial class UserAvatar : IDisposable
{
    private UserCardDto? _card;
    private UserStatusView? _status;
    private bool _online;
    private bool _offerChat;
    private string? _missingGravatar;
    private ThemeService? _themes;

    [Inject] private UserCards Cards { get; set; } = null!;

    [Inject] private Presence Presence { get; set; } = null!;

    [Inject] private IServiceProvider Services { get; set; } = null!;

    [Inject] private Localization.CoworkeeLocalizer L { get; set; } = null!;

    [Inject] private Navigation.CoworkeePages Links { get; set; } = null!;

    [CascadingParameter] private Task<Microsoft.AspNetCore.Components.Authorization.AuthenticationState>? AuthenticationState { get; set; }

    [Parameter, EditorRequired] public Guid UserId { get; set; }

    [Parameter] public Size Size { get; set; } = Size.Medium;

    /// <summary>A size in pixels beyond the MudBlazor sizes, e.g. 160 on the profile page.</summary>
    [Parameter] public int? Pixels { get; set; }

    [Parameter] public bool ShowTooltip { get; set; }

    /// <summary>The dot of the user's status (online, busy, away, ..., an empty circle while offline) with the status in the tooltip.</summary>
    [Parameter] public bool ShowPresence { get; set; } = true;

    /// <summary>In an app bar: its tooltip opens where the bar's tooltips do (beside the icon in a bar at the side).</summary>
    [CascadingParameter] private Navigation.HeaderMenuOrigins? HeaderOrigins { get; set; }

    /// <summary>A click offers "Chat" (the mini chat) and the profile, for other people while the user may chat; off inside lists that select on click.</summary>
    [Parameter] public bool OfferChat { get; set; } = true;

    private string? StyleText => Pixels is { } px ? $"width:{px}px;height:{px}px;font-size:{px / 2.5}px" : null;

    // ponytail: one size for every avatar, so the browser fetches a Gravatar once; per-size URLs when 256 px looks soft on large avatars
    private string? GravatarUrl => _card?.GravatarHash is { } hash && hash != _missingGravatar
        && !string.Equals(_themes?.ClientSettings.GetValueOrDefault(ThemeSettings.Gravatar), "false", StringComparison.OrdinalIgnoreCase)
            ? $"https://gravatar.com/avatar/{hash}?s=256&d=404"
            : null;

    private void GravatarMissing() => _missingGravatar = _card?.GravatarHash;

    private async Task LoadStatusAsync()
    {
        _status = ShowPresence ? await Presence.StatusAsync(UserId) : null;
        _online = _status is { IsOffline: false };
    }

    // the name (when asked for) and the status with its text and end: "Busy · Weekly planning · until 2:00 PM"
    private string? TooltipText
    {
        get
        {
            var parts = new List<string>();
            if (ShowTooltip && _card is not null)
            {
                parts.Add(_card.Name);
            }

            if (_status is { } status)
            {
                parts.Add(L[status.Label]);
                if (status.Text is { Length: > 0 } text)
                {
                    parts.Add(text);
                }

                if (status.Until is { } until)
                {
                    parts.Add(L["until {0}", Until(until)]);
                }
            }

            return parts.Count == 0 ? null : string.Join(" · ", parts);
        }
    }

    /// <summary>The end of a status in the user's time: the time today, else with the day.</summary>
    public static string Until(DateTimeOffset until)
    {
        var local = until.ToLocalTime();
        return local.Date == DateTimeOffset.Now.Date ? local.ToString("t", CultureInfo.CurrentCulture) : local.ToString("ddd t", CultureInfo.CurrentCulture);
    }

    private string DotStyle(UserStatusView status)
    {
        var size = Pixels is { } px ? Math.Clamp(px / 6, 10, 22) : Size switch { Size.Small => 9, Size.Large => 14, _ => 11 };
        var fill = status.IsOffline
            ? "background:var(--mud-palette-surface);box-shadow:inset 0 0 0 2px var(--mud-palette-text-disabled)"
            : $"background:{status.Css}";
        return $"position:absolute;right:-1px;bottom:-1px;width:{size}px;height:{size}px;border-radius:50%;border:2px solid var(--mud-palette-surface);box-sizing:content-box;{fill}";
    }

    private string Initials => _card is null
        ? "?"
        : string.Concat(_card.Name.Split(' ', '@', '.').Where(p => p.Length > 0).Take(2).Select(p => char.ToUpperInvariant(p[0])));

    protected override void OnInitialized()
    {
        Cards.Changed += Reload;
        Presence.Changed += PresenceChanged;
        _themes = Services.GetService<ThemeService>();
        if (_themes is not null)
        {
            _themes.Changed += SettingsChanged;
        }
    }

    protected override async Task OnParametersSetAsync()
    {
        if (_card?.Id != UserId)
        {
            _card = await Cards.GetAsync(UserId);
        }

        await LoadStatusAsync();
        _offerChat = OfferChat && _card is not null && await MayChatAsync();
    }

    private async Task<bool> MayChatAsync()
    {
        var user = AuthenticationState is null ? null : (await AuthenticationState).User;
        return ClientUser.From(user).TryGetUserId(out var me) && me != UserId && Services.GetService<ChatDock>() is not null
            && Services.GetService<Security.PermissionStore>() is { } permissions && await permissions.HasAsync(Contracts.Chat.ChatPermissions.Use);
    }

    private Task ChatAsync() => Services.GetRequiredService<ChatDock>().OpenWithAsync(UserId);

    public void Dispose()
    {
        Cards.Changed -= Reload;
        Presence.Changed -= PresenceChanged;
        if (_themes is not null)
        {
            _themes.Changed -= SettingsChanged;
        }
    }

    // the Gravatar setting switched on or off
    private void SettingsChanged() => _ = InvokeAsync(StateHasChanged);

    private void PresenceChanged(Guid userId)
    {
        if (userId == UserId && ShowPresence)
        {
            _ = InvokeAsync(async () =>
            {
                await LoadStatusAsync();
                StateHasChanged();
            });
        }
    }

    private void Reload(Guid userId)
    {
        if (userId == UserId)
        {
            _ = InvokeAsync(async () =>
            {
                _card = await Cards.GetAsync(UserId);
                StateHasChanged();
            });
        }
    }
}
