namespace Coworkee.Application.Authorization;

/// <summary>
/// This request deliberately checks no permission; the reason says who may send it and its endpoint decides between anonymous and signed in.
/// A marker only: the authorization middleware lets such a request pass.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class NoPermissionRequiredAttribute(string reason) : Attribute
{
    public string Reason { get; } = reason;
}
