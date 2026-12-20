using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Coworkee.Ide;

namespace Coworkee.Cli.Mcp;

/// <summary>Searches the published search index of the documentation; offline, the page titles.</summary>
internal static partial class DocsSearch
{
    public const string Site = "https://framework.coworkee.de/";

    // ponytail: copy of the English nav in website/mkdocs.yml, only used offline; a test keeps it in line
    public static readonly IReadOnlyList<(string Title, string Path)> Pages =
    [
        ("Home", ""),
        ("Modular architecture", "features/architecture/"),
        ("Identity and security", "features/identity/"),
        ("Multi-tenancy and settings", "features/multi-tenancy/"),
        ("Data and queries", "features/data/"),
        ("Layered data filters", "features/data-filters/"),
        ("Blazor admin UI", "features/blazor-ui/"),
        ("Realtime and collaboration", "features/realtime/"),
        ("AI assistant and MCP", "features/ai/"),
        ("Building with AI", "features/building-with-ai/"),
        ("Reporting and dashboards", "features/reporting/"),
        ("CMS pages", "features/cms/"),
        ("Dynamic entities", "features/dynamic-entities/"),
        ("External APIs", "features/external-apis/"),
        ("Localization", "features/localization/"),
        ("Aspire and observability", "features/observability/"),
        ("Files and search", "features/files/"),
        ("Use cases", "features/use-cases/"),
        ("Why Coworkee", "features/why-coworkee/"),
        ("Screenshots", "screenshots/"),
        ("Installation", "getting-started/installation/"),
        ("Solution structure", "getting-started/solution-structure/"),
        ("Your first feature", "getting-started/first-feature/"),
        ("Command line", "getting-started/cli/"),
        ("Coworkee Studio", "getting-started/studio/"),
        ("IDE extensions", "getting-started/ide-extensions/"),
        ("Manual setup", "getting-started/manual-setup/"),
        ("Starter specs", "getting-started/gallery/"),
        ("MCP server of the CLI", "getting-started/mcp/"),
        ("Assistant", "getting-started/assistant/"),
        ("Building on an existing database", "guides/existing-database/"),
        ("Modules", "fundamentals/modules/"),
        ("Messaging and pipeline", "fundamentals/messaging/"),
        ("Persistence", "fundamentals/persistence/"),
        ("DTOs and mapping", "fundamentals/dtos/"),
        ("Events and locks", "fundamentals/events/"),
        ("Events and targets", "fundamentals/event-targets/"),
        ("Entity changes", "fundamentals/entity-changes/"),
        ("HTTP APIs", "web/http-api/"),
        ("Application services", "web/application-services/"),
        ("OData and facets", "web/odata/"),
        ("Import and export", "web/import-export/"),
        ("Response filters", "web/response-filters/"),
        ("Global search", "web/global-search/"),
        ("Calendar feeds", "web/calendar-feeds/"),
        ("SDKs", "web/sdk/"),
        ("Developer portal", "web/developer-portal/"),
        ("Web components", "web/web-components/"),
        ("AirWorks client", "web/airworks/"),
        ("Permissions", "security/permissions/"),
        ("Authentication and Keycloak", "security/authentication/"),
        ("Sign-in providers", "security/sign-in-providers/"),
        ("Passkeys", "security/passkeys/"),
        ("Clients, sessions and password rules", "security/clients/"),
        ("Registration and sign-in rules", "security/registration/"),
        ("User fields", "security/user-fields/"),
        ("Sign-in pages, designs, templates and fonts", "security/sign-in-pages/"),
        ("Captcha", "security/captcha/"),
        ("API keys", "security/api-keys/"),
        ("Rate limiting", "security/rate-limiting/"),
        ("IP and domain restrictions", "security/ip-and-domain-restrictions/"),
        ("Privacy and personal data", "security/privacy/"),
        ("Client and layout", "ui/client/"),
        ("Data tables", "ui/data-table/"),
        ("Query builder", "ui/query-builder/"),
        ("Client entities", "ui/client-entities/"),
        ("Command palette", "ui/command-palette/"),
        ("Resource calendar", "ui/resource-calendar/"),
        ("Small charts", "ui/charts/"),
        ("Detail panel", "ui/detail-panel/"),
        ("Replacing components", "ui/customizing/"),
        ("Phones, installable app and push", "ui/phones-and-pwa/"),
        ("Settings and app configuration", "modules/settings/"),
        ("Features and editions", "modules/features/"),
        ("Localization", "modules/localization/"),
        ("Theming", "modules/theming/"),
        ("Auditing", "modules/auditing/"),
        ("Mailing", "modules/mailing/"),
        ("Background jobs", "modules/background-jobs/"),
        ("Realtime and notifications", "modules/realtime/"),
        ("User status", "modules/user-status/"),
        ("File storage", "modules/storage/"),
        ("Files", "modules/files/"),
        ("Record attachments", "modules/attachments/"),
        ("Search", "modules/search/"),
        ("Chat", "modules/chat/"),
        ("Comments, tags, ratings and reactions", "modules/social/"),
        ("Extended attributes", "modules/extended-attributes/"),
        ("Reporting", "modules/reporting/"),
        ("CMS pages", "modules/cms/"),
        ("Dynamic entities", "modules/dynamic-entities/"),
        ("Document templates (PDF, Word, HTML)", "modules/pdf/"),
        ("Workflows and approvals", "modules/workflows/"),
        ("Elsa workflows", "modules/workflows-elsa/"),
        ("Webhooks", "modules/webhooks/"),
        ("External APIs", "modules/external-apis/"),
        ("Rule alerts", "modules/alerts/"),
        ("Document extraction", "modules/extraction/"),
        ("AI assistant and MCP", "modules/ai/"),
        ("MCP server of the app", "modules/mcp/"),
        ("Database backups", "modules/backups/"),
        ("Retention", "modules/retention/"),
        ("Aspire app host", "hosting/aspire/"),
        ("Deployment", "hosting/deployment/"),
        ("Scaling out with Redis", "hosting/redis/"),
        ("Grafana, SigNoz and WebDataStudio", "hosting/observability/"),
        ("n8n", "hosting/n8n/"),
        ("Midway", "hosting/midway/"),
        ("Uptime Kuma", "hosting/uptime-kuma/"),
        ("PDF tools (Stirling-PDF)", "hosting/stirling-pdf/"),
        ("Testing", "testing/"),
        ("Packages and namespaces", "reference/packages/"),
        ("Changelog", "reference/changelog/"),
        ("History", "about/history/"),
        ("Symvopath in production", "showcase/symvopath/"),
    ];

    public static async Task<string> SearchAsync(string query, HttpClient http, CancellationToken cancellationToken)
    {
        var terms = Terms(query);
        if (terms.Length == 0)
        {
            return "Give words to search for.";
        }

        var (hits, offline) = await FindAsync(terms, http, cancellationToken);
        return offline
            ? "The search index is not reachable; pages by title:\n" + string.Join("\n", hits.Select(h => $"{h.Title} - {h.Url}"))
            : hits.Count > 0 ? string.Join("\n", hits.Select(h => $"{h.Title} - {h.Url}\n  {h.Snippet}")) : $"Nothing found for '{string.Join(' ', terms)}'.";
    }

    /// <summary>The best pages for <paramref name="query"/> with absolute addresses; offline the pages whose title matches, without snippet.</summary>
    public static async Task<IReadOnlyList<DocsHit>> HitsAsync(string query, HttpClient http, CancellationToken cancellationToken) =>
        Terms(query) is { Length: > 0 } terms ? (await FindAsync(terms, http, cancellationToken)).Hits : [];

    public static string Offline(IReadOnlyList<string> terms) =>
        "The search index is not reachable; pages by title:\n" + string.Join("\n", OfflineHits(terms).Select(h => $"{h.Title} - {h.Url}"));

    private static string[] Terms(string query) => query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static async Task<(IReadOnlyList<DocsHit> Hits, bool Offline)> FindAsync(string[] terms, HttpClient http, CancellationToken cancellationToken)
    {
        var query = string.Join(' ', terms);
        try
        {
            var index = await IndexAsync(http, cancellationToken);
            return ([.. index.Docs
                .Where(d => !d.Location.StartsWith("de/", StringComparison.Ordinal))
                .Select(d => (Doc: d, Text: Tags().Replace(d.Text, string.Empty)))
                .Select(d => (d.Doc, d.Text, Score: Score(d.Doc.Title, d.Text, query, terms)))
                .Where(h => h.Score > 0)
                .OrderByDescending(h => h.Score)
                .Take(8)
                .Select(h => new DocsHit(h.Doc.Title, Site + h.Doc.Location, Snippet(h.Text, terms)))], false);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return (OfflineHits(terms), true);
        }
    }

    // the IDE searches as you type: the index is fetched once per client and kept for ten minutes
    private static async Task<SearchIndex> IndexAsync(HttpClient http, CancellationToken cancellationToken)
    {
        if (Indexes.TryGetValue(http, out var cached) && DateTime.UtcNow - cached.At < TimeSpan.FromMinutes(10))
        {
            return cached.Index;
        }

        var index = await http.GetFromJsonAsync<SearchIndex>(Site + "search/search_index.json", cancellationToken) ?? throw new System.Text.Json.JsonException("The search index is empty.");
        Indexes.AddOrUpdate(http, new CachedIndex(index, DateTime.UtcNow));
        return index;
    }

    private static IReadOnlyList<DocsHit> OfflineHits(IReadOnlyList<string> terms)
    {
        var pages = Pages.Where(p => terms.Count == 0 || terms.Any(t => p.Title.Contains(t, StringComparison.OrdinalIgnoreCase) || p.Path.Contains(t, StringComparison.OrdinalIgnoreCase))).ToList();
        return [.. (pages.Count > 0 ? pages : Pages).Select(p => new DocsHit(p.Title, Site + p.Path, string.Empty))];
    }

    // the whole query in a title counts most; counts per term are capped, so long pages do not win by length
    public static int Score(string title, string text, string query, IReadOnlyList<string> terms) =>
        (Count(title, query) * 100) + (Math.Min(Count(text, query), 10) * 10)
        + terms.Sum(t => (Count(title, t) * 10) + Math.Min(Count(text, t), 5));

    private static int Count(string text, string term)
    {
        if (term.Length == 0)
        {
            return 0;
        }

        var count = 0;
        for (var index = text.IndexOf(term, StringComparison.OrdinalIgnoreCase); index >= 0; index = text.IndexOf(term, index + term.Length, StringComparison.OrdinalIgnoreCase))
        {
            count++;
        }

        return count;
    }

    private static string Snippet(string text, IReadOnlyList<string> terms)
    {
        var at = terms.Select(t => text.IndexOf(t, StringComparison.OrdinalIgnoreCase)).Where(i => i >= 0).DefaultIfEmpty(0).Min();
        var start = Math.Max(0, at - 60);
        return text.Substring(start, Math.Min(200, text.Length - start)).ReplaceLineEndings(" ");
    }

    private static readonly ConditionalWeakTable<HttpClient, CachedIndex> Indexes = [];

    private sealed record CachedIndex(SearchIndex Index, DateTime At);

    private sealed record SearchIndex([property: JsonPropertyName("docs")] IReadOnlyList<SearchDoc> Docs);

    private sealed record SearchDoc(
        [property: JsonPropertyName("location")] string Location,
        [property: JsonPropertyName("title")] string Title,
        [property: JsonPropertyName("text")] string Text);

    [GeneratedRegex("<[^>]+>")]
    private static partial Regex Tags();
}
