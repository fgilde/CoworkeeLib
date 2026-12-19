using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.DynamicEntities.Api;

namespace Coworkee.Client.Blazor.DynamicEntities.Components;

/// <summary>
/// The texts that stand for the records references name by their key alone (a record of an entity set of the app's code has no navigation in a
/// row): looked up once per key, the keys one render asks for in one call per target.
/// </summary>
// ponytail: a title is kept for the life of the session's scope and does not follow a rename of its record; an expiry when that is noticed
public sealed class ReferenceTitles(IDynamicEntitiesApi api)
{
    private readonly Dictionary<(string Target, Guid Id), Task<string?>> _titles = [];
    private readonly Dictionary<string, (HashSet<Guid> Ids, Task<IReadOnlyDictionary<Guid, string>> Load)> _asked = [];

    /// <summary>Null: the user may not see the record, or it is gone.</summary>
    public Task<string?> OfAsync(string target, Guid id)
    {
        if (_titles.TryGetValue((target, id), out var known))
        {
            return known;
        }

        if (!_asked.TryGetValue(target, out var batch))
        {
            var ids = new HashSet<Guid>();
            _asked[target] = batch = (ids, LoadAsync(target, ids));
        }

        batch.Ids.Add(id);
        return _titles[(target, id)] = PickAsync(batch.Load, id);
    }

    private static async Task<string?> PickAsync(Task<IReadOnlyDictionary<Guid, string>> load, Guid id) => (await load).GetValueOrDefault(id);

    private async Task<IReadOnlyDictionary<Guid, string>> LoadAsync(string target, HashSet<Guid> ids)
    {
        // the cells of one render ask one after the other: their keys go out together, at most 200 a call (what the server takes)
        await Task.Yield();
        _asked.Remove(target);
        var titles = new Dictionary<Guid, string>();
        try
        {
            foreach (var chunk in ids.Chunk(200))
            {
                foreach (var title in await api.LookupAsync(target, chunk))
                {
                    titles[title.Id] = title.Title;
                }
            }
        }
        catch (Exception exception) when (exception is ApiException or HttpRequestException)
        {
            // not kept: the next render asks again
            foreach (var id in ids)
            {
                _titles.Remove((target, id));
            }
        }

        return titles;
    }
}
