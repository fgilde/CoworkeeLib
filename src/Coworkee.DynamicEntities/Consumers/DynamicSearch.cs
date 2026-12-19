using Coworkee.Application.GlobalSearch;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.OData.GlobalSearch;

namespace Coworkee.DynamicEntities.Consumers;

/// <summary>The global search of every served schema with <see cref="DynamicSchema.Search"/>: display and searchable properties, a hit opens the list.</summary>
internal sealed class DynamicSearch(IServiceProvider services, DynamicRuntime runtime) : IGlobalSearchProviderSource
{
    private readonly ServedSets<IReadOnlyList<IGlobalSearchProvider>> _providers = new(runtime, sets =>
        [.. sets.Where(s => s.Search).Select(s => ODataGlobalSearch.Provider(services, s.ClrType, s.Registration.Title, s.Icon ?? "Dataset", $"/data/{s.Registration.EntitySet}"))]);

    public IReadOnlyList<IGlobalSearchProvider> Providers => _providers.Value;
}
