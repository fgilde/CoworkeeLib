using System.Diagnostics.CodeAnalysis;

namespace Coworkee.Widgets;

/// <summary>A registered widget: its custom element tag, component and options.</summary>
public sealed record WidgetRegistration(
    string Tag,
    [property: DynamicallyAccessedMembers(WidgetRegistration.ComponentMembers)] Type Component,
    WidgetAuth Auth,
    WidgetAuth SubmitRequires,
    string Title,
    string? Group,
    string? Description,
    IReadOnlyList<Type> Events)
{
    // what Blazor needs of a root component (constructor, parameters, injected properties) and the manifest reads
    internal const DynamicallyAccessedMemberTypes ComponentMembers = DynamicallyAccessedMemberTypes.All;
}
