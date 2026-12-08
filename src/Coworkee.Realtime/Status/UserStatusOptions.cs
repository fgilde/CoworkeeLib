using Coworkee.Contracts.Realtime;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.Realtime.Status;

/// <summary>
/// The statuses people choose from (<c>Coworkee:UserStatus</c> for the times), changed in code with <see cref="UserStatusServiceCollectionExtensions.AddCoworkeeUserStatuses"/>.
/// Built in: <see cref="UserStatusKeys.Busy"/> (red, do not disturb) and <see cref="UserStatusKeys.Away"/> (yellow, also set automatically after
/// <see cref="AwayAfter"/>); online and offline come from the connections and are always there.
/// </summary>
public sealed class UserStatusOptions
{
    public const string Section = "Coworkee:UserStatus";

    public const int KeyLength = 50;

    public const int TextLength = 100;

    private readonly List<UserStatusDefinitionDto> _statuses =
    [
        new(UserStatusKeys.Busy, "Busy", "error", null, DoNotDisturb: true),
        new(UserStatusKeys.Away, "Away", "warning", null, DoNotDisturb: false),
    ];

    /// <summary>Idle time in all windows of a person after which he turns away; only while <see cref="UserStatusKeys.Away"/> is registered.</summary>
    public TimeSpan AwayAfter { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>People may appear offline: others see them offline, they still get messages, calls and notifications.</summary>
    public bool AllowAppearOffline { get; set; } = true;

    public IReadOnlyList<UserStatusDefinitionDto> Statuses => _statuses;

    /// <summary>Adds a status, or replaces the one with the same key (to change the label or color of a built-in one).</summary>
    /// <param name="label">English text; translate it in the app's language files.</param>
    /// <param name="color">A theme color (<c>success</c>, <c>warning</c>, <c>error</c>, <c>info</c>, <c>primary</c>, ...) or any CSS color.</param>
    /// <param name="icon">Optional SVG markup, e.g. a MudBlazor <c>Icons.Material.Outlined.*</c> value.</param>
    /// <param name="doNotDisturb">Calls do not ring and notifications arrive silently.</param>
    public UserStatusOptions Add(string key, string label, string color, string? icon = null, bool doNotDisturb = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentException.ThrowIfNullOrWhiteSpace(color);
        if (key is UserStatusKeys.Online or UserStatusKeys.Offline || key.Length > KeyLength)
        {
            throw new ArgumentException($"'{key}' is no key for a status: online and offline come from the connections, keys have at most {KeyLength} characters.", nameof(key));
        }

        Remove(key);
        _statuses.Add(new UserStatusDefinitionDto(key, label, color, icon, doNotDisturb));
        return this;
    }

    /// <summary>Removes a status, e.g. <see cref="UserStatusKeys.Away"/> (then nobody turns away automatically either).</summary>
    public UserStatusOptions Remove(string key)
    {
        _statuses.RemoveAll(s => s.Key == key);
        return this;
    }

    public UserStatusDefinitionDto? Find(string? key) => _statuses.Find(s => s.Key == key);

    /// <summary>A status that may be stored: a registered one, or offline while people may appear offline.</summary>
    public bool Allows(string? key) => Find(key) is not null || (key == UserStatusKeys.Offline && AllowAppearOffline);

    internal TimeSpan? AutomaticAway => Find(UserStatusKeys.Away) is null || AwayAfter <= TimeSpan.Zero ? null : AwayAfter;
}

public static class UserStatusServiceCollectionExtensions
{
    /// <summary>
    /// Changes the statuses people choose from, e.g.
    /// <c>services.AddCoworkeeUserStatuses(s =&gt; s.Add("meeting", "In a meeting", "info", doNotDisturb: true).Remove(UserStatusKeys.Away))</c>; may be called by several modules.
    /// </summary>
    public static IServiceCollection AddCoworkeeUserStatuses(this IServiceCollection services, Action<UserStatusOptions> configure) => services.Configure(configure);
}
