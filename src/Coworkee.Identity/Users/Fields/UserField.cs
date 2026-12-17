using Coworkee.Contracts.Identity;
using Coworkee.Contracts.Settings;
using Coworkee.Domain;

namespace Coworkee.Identity.Users.Fields;

/// <summary>
/// A user field added on the admin page (<see cref="UserFieldSource.Ui"/>, all values set), or the admin's changes to a built-in or code field
/// (only the changed values, null follows the code). App-wide, for every tenant.
/// </summary>
[Realtime(SettingsPermissions.Manage)]
public sealed class UserField : AuditedEntity
{
    public string Key { get; set; } = string.Empty;

    public UserFieldSource Source { get; set; }

    public UserFieldType? Type { get; set; }

    public string? Label { get; set; }

    public string? Description { get; set; }

    public int? Order { get; set; }

    public bool? Required { get; set; }

    public int? MaxLength { get; set; }

    public decimal? Min { get; set; }

    public decimal? Max { get; set; }

    public List<UserFieldChoice>? Choices { get; set; }

    public UserFieldRegistration? Registration { get; set; }

    public UserFieldStep? Step { get; set; }

    public UserFieldProfile? Profile { get; set; }

    public bool? AdminColumn { get; set; }

    /// <summary>The claim; empty removes the claim of the code.</summary>
    public string? Claim { get; set; }

    public string? Link { get; set; }

    public int? Version { get; set; }

    public bool? AskExistingUsers { get; set; }

    /// <summary>A deleted field of the admin page: hidden everywhere, its values kept, restorable.</summary>
    public DateTimeOffset? ArchivedAt { get; set; }
}
