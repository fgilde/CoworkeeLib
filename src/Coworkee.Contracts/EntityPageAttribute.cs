namespace Coworkee.Contracts;

/// <summary>
/// The page of what a request created or returned, e.g. <c>[EntityPage("/orders/{Id}")]</c> on the result DTO, or on the request when its result has no
/// value (<c>[EntityPage("/admin/pdf/templates/{Key}")]</c> on a save command). The assistant gets the filled address as <c>link</c> with the tool's result
/// and opens it (or offers it) through <c>navigate</c>, which checks that the user may open it. Placeholders name properties of the result, else of the
/// request; <c>{Result}</c> is the result itself (the id a create command returns). The link is left out while one of them has no value.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class EntityPageAttribute(string template) : Attribute
{
    public string Template { get; } = template;
}
