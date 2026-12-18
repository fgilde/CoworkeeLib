using Coworkee.Application.Authorization;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Realtime;

namespace Coworkee.DynamicEntities.Consumers;

/// <summary>
/// Who may follow <c>type:&lt;Key&gt;</c> and <c>entity:&lt;Key&gt;:&lt;id&gt;</c> of a schema: whoever may view its records, in a tenant that has the schema. The
/// library's own authorizer for these topics knows the app's model only. A schema that is not served (archived, isolated) is followed by nobody;
/// a key no schema has is left to the library, which denies it. The messages carry the record's id and the names of the changed members, as for
/// compiled entities, never a value, and go to the record's tenant only.
/// </summary>
internal sealed class DynamicTopicAuthorizer(DynamicRuntime runtime, IPermissionChecker permissions, IServiceProvider services) : IRealtimeTopicAuthorizer
{
    public bool Handles(string topic) => Key(topic) is { } key && runtime.Current.ByKey(key) is not null;

    public async Task<bool> AuthorizeAsync(string topic, CancellationToken cancellationToken) =>
        Key(topic) is { } key && runtime.Served(key) is { Registration.Permission: { } permission }
        && await DynamicTenants.AllowsAsync(services, runtime.Current.ByKey(key)?.Schema, cancellationToken)
        && await permissions.IsGrantedAsync(permission, cancellationToken);

    private static string? Key(string topic) => topic.Split(':') switch
    {
        ["type", var key] => key,
        ["entity", var key, { Length: > 0 }] => key,
        _ => null,
    };
}
