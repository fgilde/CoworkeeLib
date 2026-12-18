namespace Coworkee.Application.GlobalSearch;

/// <summary>
/// Providers of the global search that come and go while the app runs (the sets of schemas made at runtime), beside the ones registered as
/// <see cref="IGlobalSearchProvider"/>. Register it as a singleton; the searcher reads <see cref="Providers"/> at every search, so the source
/// hands out a list it replaces as a whole and builds each provider once, not per read.
/// </summary>
public interface IGlobalSearchProviderSource
{
    IReadOnlyList<IGlobalSearchProvider> Providers { get; }
}
