using System.Text.Json;

namespace Coworkee.Contracts.Settings;

public static class NavigationSettings
{
    /// <summary>The navigation as JSON, in order: section rows (<c>{"section":"Insights","icon":"..."}</c>) and link rows (<c>{"key":"/shipments","section":"Shipping","hidden":true}</c>); links it does not name keep their code place.</summary>
    public const string Items = "Navigation.Items";

    /// <summary>
    /// The origins (<c>https://host:port</c>) of the entries the administrator set to open another site in the layout (<see cref="NavOpenMode.InLayout"/>,
    /// in a frame): rows of the navigation (<paramref name="navigation"/>, own links by their <c>href</c>, contributed links by their key, which is their
    /// address) and own items of the app bar (<paramref name="header"/>, <see cref="HeaderSettings.Items"/>). The web app's content security policy allows
    /// them as <c>frame-src</c>. Unreadable JSON has none.
    /// </summary>
    public static IReadOnlyList<string> FrameSources(string? navigation, string? header = null) =>
        [.. Rows<NavRow>(navigation).Where(r => r.OpenMode == NavOpenMode.InLayout).SelectMany(r => new[] { r.Href, r.Key })
            .Concat(Rows<HeaderRow>(header).Where(r => r.Link?.OpenMode == NavOpenMode.InLayout).Select(r => r.Link!.Href))
            .Select(Origin).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// The origin of an http(s) address as a source of a content security policy: scheme, host in ASCII (IDN as punycode) and a port other than the
    /// default; no user info, path or query, so nothing of the address can end the source or add a directive. Null for anything else.
    /// </summary>
    public static string? Origin(string? address) =>
        WebAddress.IsWeb(address) && Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.IdnHost.Length > 0
            ? $"{uri.Scheme}://{uri.IdnHost}{(uri.IsDefaultPort ? string.Empty : ":" + uri.Port)}"
            : null;

    private static IEnumerable<T> Rows<T>(string? json)
        where T : class
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return (JsonSerializer.Deserialize<List<T?>>(json, CoworkeeJson.Web) ?? []).OfType<T>();
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private sealed record NavRow(string? Key, string? Href, NavOpenMode OpenMode);

    private sealed record HeaderRow(HeaderLinkRow? Link);

    private sealed record HeaderLinkRow(string? Href, NavOpenMode OpenMode);
}
