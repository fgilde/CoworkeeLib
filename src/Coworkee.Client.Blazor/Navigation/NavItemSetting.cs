using System.Text.Json;
using System.Text.Json.Serialization;
using Coworkee.Client.Blazor.Security;
using Coworkee.Contracts.Settings;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// One row of the navigation setting; the position in the list is the place. A row without <see cref="Key"/> is a section row:
/// <see cref="Section"/> is its path ("A/B" nests), <see cref="Icon"/> and <see cref="Title"/> (display name) override the defaults.
/// A link row names a contributed link by its address, or an own entry (<c>link:n</c> with <see cref="Href"/>, <c>kind:id</c> with <see cref="Target"/>).
/// A link row always names its section; <see cref="Section"/> null means the top level. <see cref="OpenMode"/> overrides how the entry opens.
/// </summary>
public sealed record NavItemSetting(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Key = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Section = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Title = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Icon = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Hidden = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? Permissions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] PermissionMatch Match = PermissionMatch.Any,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<Guid>? Groups = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Href = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Target = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] NavOpenMode OpenMode = NavOpenMode.Default)
{
    /// <summary>Rows saved before <see cref="OpenMode"/> said <c>"newTab": true</c>: read as <see cref="NavOpenMode.Standalone"/> (<see cref="NavigationItems.Parse"/>), never written.</summary>
    [JsonPropertyName("newTab")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool LegacyNewTab { get; init; }

    /// <summary>Properties of the row this version does not know (written by a newer one): kept as they are, so a save does not drop them.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; init; }
}
