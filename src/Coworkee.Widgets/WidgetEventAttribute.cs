namespace Coworkee.Widgets;

/// <summary>The event name of a record a widget emits, instead of the kebab-cased type name.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class WidgetEventAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}
