using Coworkee.Contracts.DynamicEntities;
using Coworkee.Domain;
using Coworkee.DynamicEntities.Domain;

namespace Coworkee.DynamicEntities.Consumers;

/// <summary>
/// A changed schema or version reaches every client of every tenant through <see cref="DynamicEntitiesTopics.Schemas"/>: <c>type:DynamicSchema</c>
/// alone reaches only the tenant of whoever made the change.
/// </summary>
// reaches every signed-in user of every tenant, without a payload: "the schemas changed, ask again" tells nobody what changed
internal sealed class DynamicSchemaTopics : IRealtimeTopicMapper
{
    public IEnumerable<string> TopicsFor(object entity) => [];

    public IEnumerable<string> SignalsFor(object entity) => entity is DynamicSchema or DynamicSchemaVersion ? [DynamicEntitiesTopics.Schemas] : [];
}
