namespace Coworkee.Widgets;

/// <summary>A class of the widget's markup that pages may style (<c>cw-x__title</c>); listed in the manifest.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public sealed class WidgetCssPartAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}
