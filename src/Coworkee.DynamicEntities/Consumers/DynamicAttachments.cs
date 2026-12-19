using Coworkee.Contracts.DynamicEntities;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Files.Attachments;

namespace Coworkee.DynamicEntities.Consumers;

/// <summary>The files of the records: one slot per Files property of the current version, read by whoever sees the record, changed with Edit.</summary>
internal sealed class DynamicAttachments(DynamicRuntime runtime) : IRecordAttachmentTypeSource
{
    private readonly ServedSets<Dictionary<string, RecordAttachmentType>> _types = new(runtime, sets => sets.Where(s => s.Files.Count > 0)
        .ToDictionary(s => s.Registration.EntitySet, Create, StringComparer.OrdinalIgnoreCase));

    public RecordAttachmentType? Find(string entityType) => _types.Value.GetValueOrDefault(entityType);

    private static RecordAttachmentType Create(DynamicSetRegistration set)
    {
        var type = RecordAttachmentType.Create(set.ClrType, set.Registration.EntitySet).WriteRequires(DynamicEntitiesPermissions.Edit(set.Holder));
        foreach (var name in set.Files)
        {
            type.MultiSlot(name);
        }

        return type;
    }
}
