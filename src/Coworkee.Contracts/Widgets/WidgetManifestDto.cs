using System.Text.Json;

namespace Coworkee.Contracts.Widgets;

/// <summary>What the loader needs: the stylesheets and scripts of the widgets app, the overlay tag and the widgets.</summary>
public sealed record WidgetManifestDto(IReadOnlyList<string> Css, IReadOnlyList<string> Js, string Overlay, IReadOnlyList<WidgetDto> Widgets);

/// <summary>A widget: its tag, who may use it (<see cref="Auth"/>) and who may submit (<see cref="SubmitRequires"/>), parameters, events and CSS parts.</summary>
public sealed record WidgetDto(string Tag, string Title, string? Group, string? Description, string Auth, string SubmitRequires,
    IReadOnlyList<WidgetParameterDto> Parameters, IReadOnlyList<WidgetEventDto> Events, IReadOnlyList<string> CssParts);

/// <summary>
/// A parameter (or an event field); <see cref="Type"/> is one of <c>string|number|boolean|enum|json</c>. An enum lists its names in <see cref="Choices"/>
/// and their numbers in <see cref="ChoiceValues"/>: the loader passes the number, since Blazor reads no enum names from JavaScript. <see cref="Format"/>
/// <c>guid</c> marks a key written as text: one that does not read is left out like a number that does not; the others (<see cref="WidgetFormats"/>)
/// tell editors where the values come from.
/// </summary>
public sealed record WidgetParameterDto(string Name, string Attribute, string Type, bool Nullable, string? Description, JsonElement? Default,
    IReadOnlyList<string>? Choices, IReadOnlyList<long>? ChoiceValues = null, string? Format = null);

/// <summary>An event a widget emits, with the fields of its detail.</summary>
public sealed record WidgetEventDto(string Name, IReadOnlyList<WidgetParameterDto> Fields);
