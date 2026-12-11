using Microsoft.Extensions.Logging;

namespace Coworkee.Client.Blazor.Navigation;

/// <summary>Resolves <c>kind:id</c> entries of the navigation and the app bar through the <see cref="INavigationTargetProvider"/>s.</summary>
public static class NavigationTargets
{
    public static (string Kind, string Id) Split(string target)
    {
        var cut = target.IndexOf(':');
        return cut < 0 ? (target, string.Empty) : (target[..cut], target[(cut + 1)..]);
    }

    /// <summary>What the administrator may add, per provider; a failing provider only loses its own targets.</summary>
    public static async Task<IReadOnlyList<(INavigationTargetProvider Provider, IReadOnlyList<NavigationTarget> Targets)>> PickableAsync(
        IEnumerable<INavigationTargetProvider> providers, ILogger logger)
    {
        var pickable = new List<(INavigationTargetProvider, IReadOnlyList<NavigationTarget>)>();
        foreach (var provider in providers)
        {
            try
            {
                if (await provider.PickableAsync() is { Count: > 0 } targets)
                {
                    pickable.Add((provider, targets));
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "The {Kind} targets did not load", provider.Kind);
            }
        }

        return pickable;
    }

    /// <summary>The pickable target a <c>kind:id</c> entry names; null when its provider or the target is gone.</summary>
    public static NavigationTarget? Find(IEnumerable<(INavigationTargetProvider Provider, IReadOnlyList<NavigationTarget> Targets)> pickable, string target)
    {
        var (kind, id) = Split(target);
        return pickable.FirstOrDefault(p => p.Provider.Kind == kind).Targets?.FirstOrDefault(t => t.Id == id);
    }

    /// <summary>How the provider of <paramref name="target"/> (<c>kind:id</c>) opens it by default; asked after its targets loaded. Without a provider: in the layout.</summary>
    public static Contracts.Settings.NavOpenMode OpenMode(IEnumerable<INavigationTargetProvider> providers, string target)
    {
        var (kind, id) = Split(target);
        return providers.FirstOrDefault(p => p.Kind == kind)?.OpenMode(id) ?? Contracts.Settings.NavOpenMode.InLayout;
    }

    /// <summary>The address of each of <paramref name="targets"/> the current user may open (one call per kind); a failing provider only loses its own.</summary>
    public static async Task<IReadOnlyDictionary<string, string>> ResolveAsync(
        IEnumerable<INavigationTargetProvider> providers, IEnumerable<string> targets, ILogger logger)
    {
        var hrefs = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var kind in targets.Distinct(StringComparer.Ordinal).Select(t => (Target: t, Parts: Split(t))).Where(t => t.Parts.Id.Length > 0).GroupBy(t => t.Parts.Kind, StringComparer.Ordinal))
        {
            if (providers.FirstOrDefault(p => p.Kind == kind.Key) is not { } provider)
            {
                continue;
            }

            try
            {
                var openable = await provider.OpenableAsync(kind.Select(t => t.Parts.Id).Distinct(StringComparer.Ordinal));
                foreach (var (target, (_, id)) in kind.Where(t => openable.Contains(t.Parts.Id)))
                {
                    hrefs[target] = provider.Href(id);
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "The {Kind} entries did not load", kind.Key);
            }
        }

        return hrefs;
    }
}
