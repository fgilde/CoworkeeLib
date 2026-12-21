using Coworkee.Client.Blazor.Data;
using Coworkee.Contracts.Data;

namespace Coworkee.Client.Blazor.ClientEntities;

/// <summary>Sends queries of mirrored sets to their local copy, so every data table and picker profits without a change.</summary>
internal sealed class ClientEntityODataClient(IODataClient server, ClientEntities entities, DataFilterSwitch? filters = null) : IODataClient
{
    // a query no copy answers (a select, a search: a map, a lookup) starts no download, nor does its expand decide the copy's; nor does one while an
    // administrator asks for the data filters (the copy holds what he sees without them)
    public async Task<ODataPage<T>> QueryAsync<T>(string entitySet, ODataQuery query, CancellationToken cancellationToken = default) =>
        (filters?.Apply == true || (entities.Find(entitySet) is null && (!string.IsNullOrWhiteSpace(query.Select) || !string.IsNullOrWhiteSpace(query.Search)))
            ? null
            : await entities.SetAsync<T>(entitySet, query.Expand, cancellationToken)) is { } set
            ? await set.QueryAsync(query, cancellationToken)
            : await server.QueryAsync<T>(entitySet, query, cancellationToken);

    // groups start no copy: its expand is decided by the rows' queries
    public Task<IReadOnlyList<ODataGroup>> GroupAsync<T>(string entitySet, string? filter, IReadOnlyList<string> by, CancellationToken cancellationToken = default) =>
        filters?.Apply != true && entities.Find(entitySet) is ClientEntitySet<T> set
            ? set.GroupAsync(filter, by, cancellationToken)
            : server.GroupAsync<T>(entitySet, filter, by, cancellationToken);
}
