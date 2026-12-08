using Coworkee.Domain;

namespace Coworkee.Realtime.Status;

/// <summary>
/// The status a person chose (<see cref="Key"/> with text and end) and whether his windows report him away. One row per person, written on the first
/// change; without a row he is online or offline by his connections only.
/// </summary>
public sealed class UserStatus : Entity, IMultiTenant
{
    public Guid TenantId { get; set; }

    public Guid UserId { get; set; }

    /// <summary>The chosen status; null leaves it to the automatic states, <see cref="Contracts.Realtime.UserStatusKeys.Offline"/> appears offline.</summary>
    public string? Key { get; set; }

    public string? Text { get; set; }

    public DateTimeOffset? Until { get; set; }

    /// <summary>None of his windows saw him for <see cref="UserStatusOptions.AwayAfter"/>.</summary>
    public bool Away { get; set; }
}
