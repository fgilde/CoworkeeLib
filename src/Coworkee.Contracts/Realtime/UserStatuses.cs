namespace Coworkee.Contracts.Realtime;

/// <summary>
/// The keys of the built-in statuses. <see cref="Online"/> and <see cref="Offline"/> come from the connections and are never stored as a choice
/// (choosing online clears the chosen status); a stored <see cref="Offline"/> means "appear offline".
/// </summary>
public static class UserStatusKeys
{
    public const string Online = "online";
    public const string Away = "away";
    public const string Busy = "busy";
    public const string Offline = "offline";
}

/// <summary>A status people can choose.</summary>
/// <param name="Label">English text; the client translates it (<c>L[Label]</c>).</param>
/// <param name="Color">A theme color (<c>success</c>, <c>warning</c>, <c>error</c>, <c>info</c>, <c>primary</c>, <c>secondary</c>, <c>tertiary</c>, <c>dark</c>) or any CSS color.</param>
/// <param name="Icon">An optional icon (SVG markup, e.g. a MudBlazor <c>Icons.Material.*</c> value) shown in the status menu.</param>
/// <param name="DoNotDisturb">Calls do not ring and notifications arrive silently while it lasts.</param>
public sealed record UserStatusDefinitionDto(string Key, string Label, string Color, string? Icon, bool DoNotDisturb);

/// <summary>What the status menu needs: the statuses to choose from, the idle time after which a person is away, and the own status.</summary>
/// <param name="AwayAfter">Idle time after which the person turns away; null when the app removed <see cref="UserStatusKeys.Away"/>.</param>
/// <param name="AppearOffline">People may appear offline.</param>
/// <param name="Mine">The own status as chosen, also while appearing offline (<see cref="PresenceDto.Status"/> is then <see cref="UserStatusKeys.Offline"/>).</param>
public sealed record UserStatusSetupDto(IReadOnlyList<UserStatusDefinitionDto> Statuses, TimeSpan? AwayAfter, bool AppearOffline, PresenceDto Mine);

/// <summary>Chooses a status; <paramref name="Status"/> null or <see cref="UserStatusKeys.Online"/> goes back to the automatic states.</summary>
/// <param name="Until">When it ends by itself; null keeps it until the person changes it.</param>
public sealed record SetUserStatusRequest(string? Status, string? Text = null, DateTimeOffset? Until = null);

/// <summary>The windows of the person saw nobody for a while (true), or someone again (false).</summary>
public sealed record SetUserAwayRequest(bool Away);
