namespace Coworkee.Client.Blazor.Ai;

/// <summary>
/// How the assistant sees a routable page (<c>@page</c> / <see cref="Microsoft.AspNetCore.Components.RouteAttribute"/>): it finds every page the user
/// may open on its own (<see cref="AssistantPageCatalog"/>); this gives a page without a menu entry a title and a description, or hides it
/// (<see cref="Hidden"/>: never offered, never opened by the assistant). Query parameters describe themselves with
/// <see cref="System.ComponentModel.DescriptionAttribute"/> next to <c>[SupplyParameterFromQuery]</c>.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class AssistantPageAttribute(string? description = null) : Attribute
{
    public string? Description { get; } = description;

    public string? Title { get; init; }

    public bool Hidden { get; init; }
}
