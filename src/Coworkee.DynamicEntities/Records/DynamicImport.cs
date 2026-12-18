using System.Text.Json;
using Coworkee.DynamicEntities.Api;
using Coworkee.DynamicEntities.Domain;
using Coworkee.OData.Transfer;

namespace Coworkee.DynamicEntities.Records;

internal static class DynamicImport
{
    /// <summary>
    /// The import of a set: a row of a file is a record of the emitted type, and becomes the command a form would send. A row that changes a
    /// record starts from the stored one (so it has its version) and names every value of that version; a new row names the values it has.
    /// </summary>
    /// <remarks>
    /// ponytail: the row type is the record type, so the import offers every simple member of it as a field, also those every record has
    /// (TenantId, Display) and the columns of earlier versions; only the properties of the version are taken. A row type of its own when it confuses.
    /// </remarks>
    public static ODataImportRegistration For(string entitySet, Type recordType) => new(
        entitySet, recordType,
        row => new CreateDynamicRecordCommand(entitySet, Values((DynamicRecord)row, creating: true)) { Import = true },
        (id, row) => new UpdateDynamicRecordCommand(entitySet, id, Values((DynamicRecord)row, creating: false)) { Import = true },
        id => new DeleteDynamicRecordCommand(entitySet, id));

    private static Dictionary<string, JsonElement> Values(DynamicRecord row, bool creating)
    {
        if (creating)
        {
            // a new record is of the current version, whatever the file says
            row.SchemaVersion = 0;
        }

        return ((IDynamicRecord)row).Values.Where(v => !creating || v.Value is not null).ToDictionary(v => v.Key, v => RecordValues.Write(v.Value), StringComparer.Ordinal);
    }
}
