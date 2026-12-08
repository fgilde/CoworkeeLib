namespace Coworkee.Contracts.Realtime;

/// <summary>
/// Whether a person is online and the status others see. Someone who appears offline is sent as offline, exactly like someone without a connection.
/// </summary>
/// <param name="Online">At least one window of the person is connected (and he does not appear offline).</param>
/// <param name="Status">The status he chose (<see cref="UserStatusKeys"/> or one the app registered); null leaves it to the automatic states.</param>
/// <param name="Text">His short status text, e.g. "Back at 2 pm".</param>
/// <param name="Until">When the chosen status ends; after that the automatic states apply again.</param>
/// <param name="Away">None of his windows saw him for a while (<c>UserStatusOptions.AwayAfter</c>).</param>
public sealed record PresenceDto(Guid UserId, bool Online, string? Status = null, string? Text = null, DateTimeOffset? Until = null, bool Away = false)
{
    /// <summary>The status to show at <paramref name="now"/>: offline always wins, then the chosen status until it ends, then away, else online.</summary>
    public string Shown(DateTimeOffset now) =>
        !Online ? UserStatusKeys.Offline
        : Chosen(now) is { } chosen ? chosen
        : Away ? UserStatusKeys.Away
        : UserStatusKeys.Online;

    /// <summary>The chosen status while it lasts, else null.</summary>
    public string? Chosen(DateTimeOffset now) => Status is { Length: > 0 } status && (Until is null || Until > now) ? status : null;
}
