using System.Text.Json;

namespace Coworkee.Contracts.Settings;

public static class NavigationSettings
{
    /// <summary>The navigation as JSON, in order: section rows (<c>{"section":"Insights","icon":"..."}</c>) and link rows (<c>{"key":"/shipments","section":"Shipping","hidden":true}</c>); links it does not name keep their code place.</summary>
    public const string Items = "Navigation.Items";

    /// <summary>
    /// The origins (<c>https://host:port</c>) of the administrator's own links that open in the layout (<see cref="NavOpenMode.InLayout"/>, an external
    /// site in a frame): the web app's content security policy allows them as <c>frame-src</c>. Unreadable JSON has none.
    /// </summary>
    public static IReadOnlyList<string> FrameSources(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return (JsonSerializer.Deserialize<List<LinkRow?>>(json, CoworkeeJson.Web) ?? [])
                .Where(r => r is { OpenMode: NavOpenMode.InLayout } && r.Key?.StartsWith("link:", StringComparison.Ordinal) == true && WebAddress.IsWeb(r.Href))
                .Select(r => new Uri(r!.Href!).GetLeftPart(UriPartial.Authority))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private sealed record LinkRow(string? Key, string? Href, NavOpenMode OpenMode);
}
