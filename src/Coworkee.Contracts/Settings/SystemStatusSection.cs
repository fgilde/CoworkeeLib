namespace Coworkee.Contracts.Settings;

/// <summary>
/// A section of the System status page. <paramref name="Links"/> lead to the tools behind it (one shows as a button, several as a menu); the older single
/// <paramref name="Link"/> leads to details: a library page by its old address (the client resolves it) or, with <paramref name="ExternalLink"/>, a page
/// outside the app such as the job dashboard. Links win when both are set.
/// </summary>
public sealed record SystemStatusSection(
    string Key, string Title, IReadOnlyList<SystemStatusEntry> Entries, IReadOnlyList<SystemStatusProblem>? Problems = null, int Order = 0, string? Link = null,
    bool ExternalLink = false, IReadOnlyList<StatusLink>? Links = null);

/// <summary>A tool a status section leads to; <paramref name="Icon"/> is a name the client picks the icon by ("rabbitmq", "webdatastudio"), else the title.</summary>
public sealed record StatusLink(string Title, string Url, string? Icon = null, bool External = true);
