namespace Coworkee.Application.GlobalSearch;

/// <summary>
/// Providers of the global search that come and go while the app runs (the sets of schemas made at runtime), beside the ones registered as
/// <see cref="IGlobalSearchProvider"/>. Register it as a singleton; a searcher reads <see cref="Providers"/> once, when its scope (a request) first
/// searches, so the source hands out a list it replaces as a whole and builds each provider once, not per read. A provider can be older than the
/// sets it reads: it checks at every search that its set still exists.
/// </summary>
public interface IGlobalSearchProviderSource
{
    IReadOnlyList<IGlobalSearchProvider> Providers { get; }
}
