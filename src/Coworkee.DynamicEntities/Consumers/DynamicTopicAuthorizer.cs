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
/// <remarks>
/// Asked when a client subscribes, as for compiled entities: a subscription that exists lasts until the client connects or subscribes again, also
/// after its permission was revoked or its tenant left the schema's tenants. A change of a schema sends <c>global:dynamic-schemas</c> to everyone;
/// a client that subscribes again on it is checked again (Task 16: the client package has to, nothing on the server ends a subscription).
/// </remarks>
internal sealed class DynamicTopicAuthorizer(DynamicRuntime runtime, IPermissionChecker permissions, IServiceProvider services) : IRealtimeTopicAuthorizer
{
    // a schema that is not served because the app's code has an entity of its name is not this one's to answer: the topic is the compiled entity's
    public bool Handles(string topic) => Key(topic) is { } key && (runtime.Served(key) is not null || (runtime.Current.ByKey(key) is not null && !runtime.IsCompiled(key)));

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
