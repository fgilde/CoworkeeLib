using System.Text.Json;
using System.Text.Json.Serialization;
using Coworkee.Client.Blazor.Security;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// One entry of the header setting; the position in the list is the item's place. With <see cref="Permissions"/> the item shows only to
/// users who have any or all (<see cref="Match"/>) of them, with <see cref="Groups"/> only to members of those groups or their sub-groups.
/// </summary>
public sealed record HeaderItemSetting(
    string Id,
    HeaderPlacement Placement,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Permissions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] PermissionMatch Match = PermissionMatch.Any,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Guid>? Groups = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HeaderLink? Link = null)
{
    /// <summary>The limits of this item as the shared "visible for" rule.</summary>
    [JsonIgnore]
    public VisibleFor Rule => new(Permissions, Match, Groups);

    /// <summary>Properties of the item this version does not know (written by a newer one): kept as they are, so a save does not drop them.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; init; }
}
