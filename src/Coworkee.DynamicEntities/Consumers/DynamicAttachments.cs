using Coworkee.Application.Authorization;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.DynamicEntities.Runtime;
using Coworkee.Files.Attachments;
using Microsoft.Extensions.DependencyInjection;

namespace Coworkee.DynamicEntities.Consumers;

/// <summary>
/// The files of the records: one slot per Files property of the current version, read by whoever sees the record, changed with Edit; a property
/// with a read or write permission asks it too, for every path that checks attachments (files endpoint, document import).
/// </summary>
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

        if (set.FilePermissions.Count > 0)
        {
            type.Authorize(async (services, access, cancellationToken) =>
                !set.FilePermissions.TryGetValue(access.Slot, out var permissions) || (access.Write ? permissions.Write : permissions.Read) is not { } permission
                || await services.GetRequiredService<IPermissionChecker>().IsGrantedAsync(permission, cancellationToken));
        }

        return type;
    }
}
