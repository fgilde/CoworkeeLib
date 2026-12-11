namespace Coworkee.Client.Blazor.Navigation;

/// <summary>A thing a module lets the administrator put into the navigation or the header (a report, later a CMS page): <c>kind:id</c> entries.</summary>
public interface INavigationTargetProvider
{
    /// <summary>The kind in the entry key, e.g. <c>report</c>.</summary>
    string Kind { get; }

    /// <summary>Plain English name of the kind, localized by the caller.</summary>
    string Label { get; }

    string Icon { get; }

    /// <summary>What the administrator may add.</summary>
    Task<IReadOnlyList<NavigationTarget>> PickableAsync(CancellationToken ct = default);

    /// <summary>Which of <paramref name="ids"/> the current user may open.</summary>
    Task<IReadOnlySet<string>> OpenableAsync(IEnumerable<string> ids, CancellationToken ct = default);

    string Href(string id);

    /// <summary>
    /// How an entry of the target opens unless the administrator chose otherwise; asked after <see cref="PickableAsync"/> or <see cref="OpenableAsync"/>
    /// (raise <see cref="Changed"/> when it changes). In the layout unless the provider says otherwise.
    /// </summary>
    Contracts.Settings.NavOpenMode OpenMode(string id) => Contracts.Settings.NavOpenMode.InLayout;

    /// <summary>The targets or who may open them changed (e.g. a report shared, unshared or deleted).</summary>
    event Action? Changed;
}

/// <summary><paramref name="Access"/> is a read-only text of who may open it (it comes from the target's own sharing); null means everyone who may use the module.</summary>
public sealed record NavigationTarget(string Id, string Title, string? Access);
