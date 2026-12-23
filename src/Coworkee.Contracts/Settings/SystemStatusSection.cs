namespace Coworkee.Contracts.Settings;

/// <summary>
/// A section of the System status page. <paramref name="Links"/> lead to the tools behind it (one shows as a button, several as a menu); the older single
/// <paramref name="Link"/> leads to details: a library page by its old address (the client resolves it) or, with <paramref name="ExternalLink"/>, a page
/// outside the app such as the job dashboard. Links win when both are set. <paramref name="Actions"/> are what administrators may do about the section's
/// problems: for all of them, and for each problem with a <see cref="SystemStatusProblem.Key"/> (<c>POST /api/v1/system/status/actions</c>).
/// </summary>
public sealed record SystemStatusSection(
    string Key, string Title, IReadOnlyList<SystemStatusEntry> Entries, IReadOnlyList<SystemStatusProblem>? Problems = null, int Order = 0, string? Link = null,
    bool ExternalLink = false, IReadOnlyList<StatusLink>? Links = null, IReadOnlyList<SystemStatusAction>? Actions = null);

/// <summary>
/// An action of a status section: <paramref name="Title"/> for one problem, <paramref name="AllTitle"/> for the <paramref name="Count"/> it covers in all
/// (no button for all while it is 0). <paramref name="Destructive"/> ones ask with a red button.
/// </summary>
public sealed record SystemStatusAction(string Id, string Title, string AllTitle, int Count, bool Destructive = false);

/// <summary>Runs <paramref name="Action"/> of the status section <paramref name="Section"/> for the problem <paramref name="Key"/>, or for all without one.</summary>
public sealed record SystemStatusActionRequest(string Section, string Action, string? Key = null);

/// <summary>A tool a status section leads to; <paramref name="Icon"/> is a name the client picks the icon by ("rabbitmq", "webdatastudio"), else the title.</summary>
public sealed record StatusLink(string Title, string Url, string? Icon = null, bool External = true);
