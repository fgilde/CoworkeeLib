using System.Reflection;
using Coworkee.Contracts.Widgets;

namespace Coworkee.Widgets;

public static class WidgetEventName
{
    /// <summary>The name of <see cref="WidgetEventAttribute"/>, else the kebab-cased type name: <c>ShipmentSelected</c> -> <c>shipment-selected</c>.</summary>
    public static string Of(Type t) => t.GetCustomAttribute<WidgetEventAttribute>()?.Name ?? WidgetAttributes.Kebab(t.Name);
}
