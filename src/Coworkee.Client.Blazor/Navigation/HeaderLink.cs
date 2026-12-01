using System.Text.Json.Serialization;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>
/// What an own entry of the app bar shows: a link (<see cref="Href"/>, relative or absolute) or a target of a module (<see cref="Target"/> is
/// <c>kind:id</c>, e.g. <c>report:7</c>; the address comes from its <see cref="INavigationTargetProvider"/>).
/// </summary>
public sealed record HeaderLink(
    string Title,
    string Icon,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Href = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool NewTab = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Target = null);
