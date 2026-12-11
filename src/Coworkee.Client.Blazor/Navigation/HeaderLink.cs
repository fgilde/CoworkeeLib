using System.Text.Json.Serialization;
using Coworkee.Contracts.Settings;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// What an own entry of the app bar shows: a link (<see cref="Href"/>, relative or absolute) or a target of a module (<see cref="Target"/> is
/// <c>kind:id</c>, e.g. <c>report:7</c>; the address comes from its <see cref="INavigationTargetProvider"/>). <see cref="OpenMode"/> is how it opens, as
/// for an entry of the navigation (<see cref="HeaderItems.Opens"/>).
/// </summary>
public sealed record HeaderLink(
    string Title,
    string Icon,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Href = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Target = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] NavOpenMode OpenMode = NavOpenMode.Default)
{
    /// <summary>Links saved before <see cref="OpenMode"/> said <c>"newTab": true</c>: read as <see cref="NavOpenMode.Standalone"/> (<see cref="HeaderItems.Parse"/>), never written.</summary>
    [JsonPropertyName("newTab")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool LegacyNewTab { get; init; }
}
