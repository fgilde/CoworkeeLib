using Coworkee.Contracts.DynamicEntities;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>Schemas as a publish leaves them: the versions with their columns planned one after the other.</summary>
internal static class TestSchemas
{
    public static DynamicPropertyDefinition Property(int id, string name, DynamicPropertyType type) => new(new Guid(id, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1]), name, type);

    public static DynamicPropertyDefinition Reference(int id, string name, string target, bool belongsTo = false) =>
        Property(id, name, DynamicPropertyType.Reference) with { Reference = new DynamicReference(target, belongsTo) };

    public static DynamicSchemaDefinition Definition(params DynamicPropertyDefinition[] properties) => new(properties: properties);

    public static (DynamicSchema Schema, IReadOnlyList<DynamicSchemaVersion> Versions) Publish(string key, string entitySet, params DynamicSchemaDefinition[] versions) =>
        Publish(new DynamicSchema { Key = key, EntitySet = entitySet }, versions);

    public static (DynamicSchema Schema, IReadOnlyList<DynamicSchemaVersion> Versions) Publish(DynamicSchema schema, params DynamicSchemaDefinition[] versions)
    {
        IReadOnlyList<DynamicColumn> columns = [];
        var rows = new List<DynamicSchemaVersion>();
        foreach (var definition in versions)
        {
            var plan = DynamicColumnPlan.Plan(columns, definition, rows.Count + 1);
            columns = plan.Columns;
            rows.Add(new DynamicSchemaVersion { SchemaId = schema.Id, Number = rows.Count + 1, Definition = DynamicDefinitionJson.Serialize(plan.Definition) });
        }

        schema.Columns = DynamicDefinitionJson.SerializeColumns(columns);
        schema.CurrentVersion = rows.Count;
        return (schema, rows);
    }

    public static DynamicModelSnapshot Build(params (DynamicSchema Schema, IReadOnlyList<DynamicSchemaVersion> Versions)[] published) =>
        DynamicTypeBuilder.Build(published, DynamicModelSnapshot.Empty, 1);

    public static IReadOnlyDictionary<string, object?> Values(this DynamicRecord record) => ((Api.IDynamicRecord)record).Values;

    public static DynamicRecord New(this DynamicSetModel set, int version = 0)
    {
        var record = (DynamicRecord)Activator.CreateInstance(set.ClrType)!;
        record.SchemaVersion = version;
        return record;
    }
}
