using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests;

/// <summary>The schemas of the tests, as <c>GET /api/v1/dynamic/schemas</c> describes them.</summary>
internal static class Schemas
{
    public const string SecretPermission = "Dynamic.Move.Secret";

    public static readonly DynamicPropertyDefinition Number = Property(1, "Number", DynamicPropertyType.Text, "Nummer") with { Group = "General", Required = RequiredMode.Block };

    /// <summary>An integer in version 1, a number since version 2: the old column has the member <c>Volume_Old</c>.</summary>
    public static readonly DynamicPropertyDefinition Volume = Property(2, "Volume", DynamicPropertyType.Number, "Volumen") with { Group = "General", Order = 1, Min = 0, Max = 100 };

    public static readonly DynamicPropertyDefinition Note = Property(3, "Note", DynamicPropertyType.Text) with { Group = "More", Order = 2 };

    public static readonly DynamicPropertyDefinition Reference = Property(4, "Reference", DynamicPropertyType.Text) with { Group = "More", Order = 2 };

    public static readonly DynamicPropertyDefinition Customer =
        Property(5, "Customer", DynamicPropertyType.Reference) with { Group = "General", Order = 3, Reference = new DynamicReference("Customer") };

    public static readonly DynamicPropertyDefinition Price = Property(6, "Price", DynamicPropertyType.Money) with { Group = "More", Order = 4 };

    public static readonly DynamicPropertyDefinition Day = Property(7, "Day", DynamicPropertyType.Date) with { Group = "More", Order = 5, Default = JsonSerializer.SerializeToElement("2026-12-18") };

    public static readonly DynamicPropertyDefinition Internal = Property(8, "Internal", DynamicPropertyType.Text) with { Order = 6, ShowInList = false, ShowInDialog = false };

    public static readonly DynamicPropertyDefinition Total = Property(9, "Total", DynamicPropertyType.Number) with { Group = "More", Order = 7, Formula = "{Volume} * 2" };

    public static readonly DynamicPropertyDefinition Secret = Property(10, "Secret", DynamicPropertyType.Text) with { Group = "More", Order = 8, WritePermission = SecretPermission };

    private static readonly DynamicGroupDefinition[] Groups =
    [
        new("General", new Dictionary<string, string> { ["en"] = "General", ["de"] = "Allgemein" }, 0),
        new("More", new Dictionary<string, string> { ["en"] = "More details" }, 1),
    ];

    public static DynamicPropertyDefinition Property(int id, string name, DynamicPropertyType type, string? german = null) => new(Id(id), name, type)
    {
        Titles = german is null ? new Dictionary<string, string> { ["en"] = name } : new Dictionary<string, string> { ["en"] = name, ["de"] = german },
        ColumnId = Id(100 + id),
    };

    public static Guid Id(int id) => new(id, 0, 0, [0, 0, 0, 0, 0, 0, 0, 1]);

    /// <summary>Two versions: version 2 has <see cref="Reference"/> instead of <see cref="Note"/> and <see cref="Volume"/> as a number.</summary>
    public static DynamicSchemaDescriptionDto Move(DynamicGroupingStyle grouping = DynamicGroupingStyle.Line, params DynamicPropertyDefinition[] more)
    {
        var volumeBefore = Volume with { Type = DynamicPropertyType.Integer, ColumnId = Id(200) };
        DynamicPropertyDefinition[] first = [Number, volumeBefore, Note, Customer];
        DynamicPropertyDefinition[] second = [Number, Volume, Reference, Customer, Price, Day, Internal, Total, Secret, .. more];
        return new("Move", "Moves", new Dictionary<string, string> { ["en"] = "Moves", ["de"] = "Umzüge" }, null, "{{Number}}", grouping, Permissions("Move"),
            Documents: false, LocalCopies: false, History: false, ListDefaults: null, CurrentVersion: 2,
            [
                new(1, new DynamicSchemaDefinition(Groups, first), Members(first, (Volume.Id, "Volume_Old"), (Note.Id, "Note_Old"))),
                new(2, new DynamicSchemaDefinition(Groups, second), Members(second)),
            ],
            [.. first.Concat(second).DistinctBy(p => p.ColumnId).Select(p => new DynamicColumn(p.ColumnId!.Value, p.Id, p.Name, p.Type, null, 1, p.Reference?.Target))]);
    }

    public static DynamicSchemaDescriptionDto CustomerSchema()
    {
        DynamicPropertyDefinition[] properties = [Property(20, "Name", DynamicPropertyType.Text)];
        return new("Customer", "Customers", new Dictionary<string, string> { ["en"] = "Customers" }, null, "{{Name}}", DynamicGroupingStyle.Line, Permissions("Customer"),
            false, false, false, null, 1, [new(1, new DynamicSchemaDefinition(properties: properties), Members(properties))],
            [new DynamicColumn(Id(120), Id(20), "Name", DynamicPropertyType.Text, null, 1)]);
    }

    /// <summary>A schema whose records belong to a customer: no entry of the menu.</summary>
    public static DynamicSchemaDescriptionDto Contact()
    {
        DynamicPropertyDefinition[] properties =
        [
            Property(30, "Name", DynamicPropertyType.Text),
            Property(31, "Customer", DynamicPropertyType.Reference) with { Reference = new DynamicReference("Customer", BelongsTo: true) },
        ];
        return new("Contact", "Contacts", new Dictionary<string, string> { ["en"] = "Contacts" }, null, null, DynamicGroupingStyle.Line, Permissions("Customer"),
            false, false, false, null, 1, [new(1, new DynamicSchemaDefinition(properties: properties), Members(properties))],
            [new DynamicColumn(Id(130), Id(30), "Name", DynamicPropertyType.Text, null, 1), new DynamicColumn(Id(131), Id(31), "Customer", DynamicPropertyType.Reference, null, 1, "Customer", true)]);
    }

    public static DynamicSchemaPermissionsDto Permissions(string key) => new(
        DynamicEntitiesPermissions.View(key), DynamicEntitiesPermissions.Create(key), DynamicEntitiesPermissions.Edit(key),
        DynamicEntitiesPermissions.Delete(key), DynamicEntitiesPermissions.Import(key), DynamicEntitiesPermissions.Export(key));

    // as the server names them: a reference by its key, "belongs to" by OwnerId
    private static Dictionary<Guid, string> Members(IEnumerable<DynamicPropertyDefinition> properties, params (Guid Id, string Member)[] renamed) => properties.ToDictionary(
        p => p.Id,
        p => renamed.FirstOrDefault(r => r.Id == p.Id).Member
            ?? (p.Reference is { BelongsTo: true } ? "OwnerId" : p.Type == DynamicPropertyType.Reference ? p.Name + DynamicNames.KeySuffix : p.Name));
}
