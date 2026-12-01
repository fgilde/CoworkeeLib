namespace Coworkee.Contracts.Settings;

public static class NavigationSettings
{
    /// <summary>The navigation as JSON, in order: section rows (<c>{"section":"Insights","icon":"..."}</c>) and link rows (<c>{"key":"/shipments","section":"Shipping","hidden":true}</c>); links it does not name keep their code place.</summary>
    public const string Items = "Navigation.Items";
}
