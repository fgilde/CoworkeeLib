using System.Text.Json.Serialization;
using Coworkee.Client.Blazor.Security;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// One row of the navigation setting; the position in the list is the place. A row without <see cref="Key"/> is a section row:
/// <see cref="Section"/> is its path ("A/B" nests), <see cref="Icon"/> and <see cref="Title"/> (display name) override the defaults.
/// A link row names a contributed link by its address, or an own entry (<c>link:n</c> with <see cref="Href"/>, <c>kind:id</c> with <see cref="Target"/>).
/// A link row always names its section; <see cref="Section"/> null means the top level.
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
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool NewTab = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Target = null);
