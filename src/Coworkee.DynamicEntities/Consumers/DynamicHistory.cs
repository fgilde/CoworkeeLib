using Coworkee.Auditing.History;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.DynamicEntities.Api;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Records;
using Coworkee.DynamicEntities.Runtime;

namespace Coworkee.DynamicEntities.Consumers;

/// <summary>The history of the records of every served schema with <see cref="DynamicSchema.History"/>; a restore sends <see cref="UpdateDynamicRecordCommand"/>.</summary>
internal sealed class DynamicHistory(DynamicRuntime runtime) : IEntityHistorySource
{
    private readonly ServedSets<Dictionary<string, EntityHistoryRegistration>> _sets = new(runtime, sets => sets.Where(s => s.History)
        .ToDictionary(s => s.Registration.EntitySet, Create, StringComparer.OrdinalIgnoreCase));

    public EntityHistoryRegistration? Find(string entitySet) => _sets.Value.GetValueOrDefault(entitySet);

    public IEnumerable<EntityHistoryRegistration> All => _sets.Value.Values;

    // the earlier values by the names of the record's version: the command checks them as an edit would, with the Edit permission
    private static EntityHistoryRegistration Create(DynamicSetRegistration set) =>
        EntityHistoryRegistration.Create(set.ClrType, set.Registration.EntitySet, DynamicEntitiesPermissions.Edit(set.Holder), record =>
            new UpdateDynamicRecordCommand(set.Registration.EntitySet, ((DynamicRecord)record).Id,
                ((IDynamicRecord)record).Values.ToDictionary(v => v.Key, v => RecordValues.Write(v.Value), StringComparer.OrdinalIgnoreCase)));
}
