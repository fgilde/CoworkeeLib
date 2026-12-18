using System.Reflection;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Domain;
using Coworkee.DynamicEntities.Api;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Runtime;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>The record types emitted for published schemas and the snapshot that holds them. No database.</summary>
public sealed class TypeBuilderTests
{
    private static DynamicPropertyDefinition Number => Property(1, "Number", DynamicPropertyType.Text);

    private static DynamicPropertyDefinition Volume => Property(2, "Volume", DynamicPropertyType.Number);

    private static DynamicPropertyDefinition Date => Property(3, "Date", DynamicPropertyType.Date);

    private static DynamicPropertyDefinition Price => Property(4, "Price", DynamicPropertyType.Money);

    private static DynamicPropertyDefinition Notes => Property(5, "Notes", DynamicPropertyType.LongText);

    private static (DynamicSchema Schema, IReadOnlyList<DynamicSchemaVersion> Versions) Customer => Publish("Customer", "Customers", Definition(Property(20, "Name", DynamicPropertyType.Text)));

    private static string[] Declared(Type type) => [.. type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(p => p.Name)];

    [Fact]
    public void A_schema_becomes_a_type_named_by_its_key()
    {
        var snapshot = DynamicTypeBuilder.Build([Publish("Move", "Moves", Definition(Number, Volume, Date, Price))], DynamicModelSnapshot.Empty, 7);

        snapshot.Generation.ShouldBe(7);
        snapshot.Failures.ShouldBeEmpty();
        var type = snapshot.Find("Move")!.ClrType;
        snapshot.Find("moves")!.ClrType.ShouldBe(type);
        snapshot.Find(type)!.Schema.Key.ShouldBe("Move");
        type.Name.ShouldBe("Move");
        type.Namespace.ShouldBe("Coworkee.Dynamic");
        type.BaseType.ShouldBe(typeof(DynamicRecord));
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(p => (p.Name, p.PropertyType)).ShouldBe(
            [("Number", typeof(string)), ("Volume", typeof(decimal?)), ("Date", typeof(DateOnly?)), ("Price", typeof(decimal?)), ("PriceCurrency", typeof(string))]);
        ((IDynamicRecord)snapshot.Find("Move")!.New()).Schema.ShouldBe("Move");
    }

    [Fact]
    public void The_assembly_of_a_record_type_is_no_library_assembly()
    {
        var assembly = Build(Publish("Move", "Moves", Definition(Number))).Find("Move")!.ClrType.Assembly;

        assembly.GetName().Name!.ShouldStartWith("DynamicEntities.S");
        assembly.GetCustomAttributes<AssemblyMetadataAttribute>().ShouldNotContain(a => a.Key == "Coworkee.Library");
        // the import lists a set as one of the library by this rule
        var isLibrary = typeof(OData.ODataEntityRegistry).Assembly.GetType("Coworkee.OData.Transfer.Import.ImportService")!
            .GetMethod("IsLibrary", BindingFlags.NonPublic | BindingFlags.Static)!;
        isLibrary.Invoke(null, [Build(Publish("Move", "Moves", Definition(Number))).Find("Move")!.ClrType]).ShouldBe(false);
        isLibrary.Invoke(null, [typeof(DynamicSchema)]).ShouldBe(true);
    }

    [Fact]
    public void Attributes_follow_the_schema()
    {
        var copied = new DynamicSchema { Key = "Customer", EntitySet = "Customers", LocalCopies = true };
        var child = new DynamicSchema { Key = "Position", EntitySet = "Positions", PermissionMode = DynamicPermissionMode.Owner };
        var snapshot = Build(
            Publish(child, Definition(Reference(10, "Move", "Move", belongsTo: true))),
            Publish("Move", "Moves", Definition(Number, Price with { Sensitive = true }, Reference(11, "Customer", "Customer") with { Sensitive = true })),
            Publish(copied, Definition(Number)));

        var move = snapshot.Find("Move")!.ClrType;
        move.GetCustomAttribute<RealtimeAttribute>()!.Permission.ShouldBe("Dynamic.Move.View");
        move.GetCustomAttribute<ClientEntityAttribute>().ShouldBeNull();
        move.GetProperties().Where(p => p.GetCustomAttribute<SensitiveAttribute>() is not null).Select(p => p.Name).ShouldBe(["Price", "PriceCurrency", "CustomerId"], ignoreOrder: true);
        snapshot.Find("Customer")!.ClrType.GetCustomAttribute<ClientEntityAttribute>().ShouldNotBeNull();
        // the permissions of the schema it belongs to
        snapshot.Find("Position")!.ClrType.GetCustomAttribute<RealtimeAttribute>()!.Permission.ShouldBe("Dynamic.Move.View");
        snapshot.Sets.Select(s => s.Schema.Key).ShouldBe(["Customer", "Move", "Position"]);
    }

    [Fact]
    public void An_unchanged_shape_keeps_its_type_and_a_cosmetic_change_too()
    {
        var first = Build(Publish("Move", "Moves", Definition(Number, Volume)));
        var titled = Definition(
            Number with { Titles = new Dictionary<string, string> { ["en"] = "No." }, Order = 3, Required = RequiredMode.Block, Unique = true, MaxLength = 20 },
            Volume with { Min = 0, Facet = FacetMode.Range, Indexed = true, ShowInList = false });

        var second = DynamicTypeBuilder.Build([Publish("Move", "Moves", Definition(Number, Volume), titled)], first, 2);

        second.Find("Move")!.ClrType.ShouldBeSameAs(first.Find("Move")!.ClrType);
        second.Find("Move")!.ShapeHash.ShouldBe(first.Find("Move")!.ShapeHash);
        second.Find("Move")!.Definition(2).Properties[0].Unique.ShouldBeTrue();
    }

    [Fact]
    public void Fifty_builds_of_one_shape_emit_one_type()
    {
        var snapshot = Build(Publish("Move", "Moves", Definition(Number, Volume)), Customer);
        var type = snapshot.Find("Move")!.ClrType;
        var assemblies = Emitted();

        for (var generation = 2; generation <= 51; generation++)
        {
            snapshot = DynamicTypeBuilder.Build([Publish("Move", "Moves", Definition(Number, Volume)), Customer], snapshot, generation);
            snapshot.Find("Move")!.ClrType.ShouldBeSameAs(type);
        }

        Emitted().ShouldBe(assemblies);

        var changed = DynamicTypeBuilder.Build([Publish("Move", "Moves", Definition(Number, Volume, Date)), Customer], snapshot, 52);
        changed.Find("Move")!.ClrType.ShouldNotBe(type);
        changed.Find("Customer")!.ClrType.ShouldBeSameAs(snapshot.Find("Customer")!.ClrType);
        Emitted().ShouldBe(assemblies + 1);

        // other tests emit meanwhile: xunit runs the classes of this assembly one after the other (CollectionPerAssembly)
        static int Emitted() => AppDomain.CurrentDomain.GetAssemblies().Count(a => a.GetName().Name!.StartsWith("DynamicEntities.S", StringComparison.Ordinal));
    }

    [Fact]
    public void A_new_property_gives_a_new_type_and_referrers_follow()
    {
        var position = Publish("Position", "Positions", Definition(Reference(10, "Move", "Move")));
        var first = Build(position, Publish("Move", "Moves", Definition(Number)), Customer);

        var second = DynamicTypeBuilder.Build([position, Publish("Move", "Moves", Definition(Number), Definition(Number, Volume)), Customer], first, 2);

        var move = second.Find("Move")!.ClrType;
        move.ShouldNotBe(first.Find("Move")!.ClrType);
        second.Find("Position")!.ClrType.ShouldNotBe(first.Find("Position")!.ClrType);
        second.Find("Position")!.ClrType.GetProperty("Move")!.PropertyType.ShouldBe(move);
        first.Find("Position")!.ClrType.GetProperty("Move")!.PropertyType.ShouldBe(first.Find("Move")!.ClrType);
        second.Find("Customer")!.ClrType.ShouldBeSameAs(first.Find("Customer")!.ClrType);
        // the type of the shape before is found in its own snapshot only
        second.Find(first.Find("Move")!.ClrType).ShouldBeNull();
    }

    [Fact]
    public void Schemas_that_refer_to_each_other_and_to_themselves_are_emitted_together()
    {
        var snapshot = Build(
            Publish("Move", "Moves", Definition(Reference(10, "Customer", "Customer"), Reference(11, "Before", "Move"))),
            Publish("Customer", "Customers", Definition(Reference(12, "LastMove", "Move"))));

        var (move, customer) = (snapshot.Find("Move")!.ClrType, snapshot.Find("Customer")!.ClrType);
        move.GetProperty("Customer")!.PropertyType.ShouldBe(customer);
        move.GetProperty("Before")!.PropertyType.ShouldBe(move);
        customer.GetProperty("LastMove")!.PropertyType.ShouldBe(move);
        move.Assembly.ShouldBe(customer.Assembly);

        var record = snapshot.Find("Move")!.New();
        var id = Guid.NewGuid();
        record.SetValue("Before", id);
        move.GetProperty("BeforeId")!.GetValue(record).ShouldBe(id);
    }

    [Fact]
    public void GetValue_and_SetValue_work_by_property_name()
    {
        var customer = Reference(10, "Customer", "Users");
        var set = Build(Publish("Move", "Moves",
            Definition(Number, Volume, Date, customer),
            Definition(Number, Volume with { Name = "Capacity" }, Date, customer, Notes))).Find("Move")!;
        var id = Guid.NewGuid();

        var old = set.New(version: 1);
        old.SetValue("Volume", 5m);
        old.GetValue("Volume").ShouldBe(5m);
        old.SetValue("Customer", id);
        set.ClrType.GetProperty("CustomerId")!.GetValue(old).ShouldBe(id);
        old.GetValue("Customer").ShouldBe(id);
        old.Values.Keys.ShouldBe(["Number", "Volume", "Date", "Customer"], ignoreOrder: true);
        old.Values["Volume"].ShouldBe(5m);
        Should.Throw<ArgumentException>(() => old.SetValue("Nope", 1));
        Should.Throw<ArgumentException>(() => old.GetValue("Notes"));
        Should.Throw<ArgumentException>(() => old.SetValue("Capacity", 1m));

        // the member is the same, the name is the one of the record's version; a record without a version yet has the current one
        var current = set.New();
        current.SetValue("Capacity", 7);
        current.GetValue("Capacity").ShouldBe(7m);
        current.Values.Keys.ShouldBe(["Number", "Capacity", "Date", "Customer", "Notes"], ignoreOrder: true);
        Should.Throw<ArgumentException>(() => current.GetValue("Volume"));
        set.MemberOf(1, "Volume").ShouldBe(set.MemberOf(2, "Capacity"));
        set.MemberOf(2, "Volume").ShouldBeNull();

        // texts are read as the type of the property
        current.SetValue("Date", "2026-12-18");
        current.GetValue("Date").ShouldBe(new DateOnly(2026, 12, 18));
        current.SetValue("Customer", id.ToString());
        current.GetValue("Customer").ShouldBe(id);
        current.SetValue("Capacity", "2.5");
        current.GetValue("Capacity").ShouldBe(2.5m);
        current.SetValue("Capacity", null);
        current.GetValue("Capacity").ShouldBeNull();
        Should.Throw<ArgumentException>(() => current.SetValue("Date", "soon"));

        // a version this host has not read yet
        Should.Throw<DynamicSchemaChangedException>(() => set.New(version: 3).GetValue("Number"));
    }

    [Fact]
    public void A_money_and_a_reference_property_map_two_members()
    {
        var snapshot = Build(
            Customer,
            Publish("Move", "Moves", Definition(Price, Reference(10, "Customer", "Customer"), Reference(11, "Assignee", "Users"), Property(12, "Papers", DynamicPropertyType.Files))),
            Publish("Position", "Positions", Definition(Reference(13, "Move", "Move", belongsTo: true))));
        var (move, position) = (snapshot.Find("Move")!, snapshot.Find("Position")!);

        // the navigations follow the members with a column
        Declared(move.ClrType).ShouldBe(["Price", "PriceCurrency", "CustomerId", "AssigneeId", "Customer"]);
        move.ClrType.GetProperty("Customer")!.PropertyType.ShouldBe(snapshot.Find("Customer")!.ClrType);
        (move.MemberOf(1, "Price"), move.MemberOf(1, "PriceCurrency"), move.MemberOf(1, "Customer"), move.MemberOf(1, "Assignee"), move.MemberOf(1, "Papers"))
            .ShouldBe(("Price", "PriceCurrency", "CustomerId", "AssigneeId", null));

        var record = move.New();
        record.SetValue("Price", 12.5m);
        record.SetValue("PriceCurrency", "EUR");
        record.Values.ShouldBe(new Dictionary<string, object?> { ["Price"] = 12.5m, ["PriceCurrency"] = "EUR", ["Customer"] = null, ["Assignee"] = null }, ignoreOrder: true);

        // "belongs to": the navigation only, the key is the base member
        Declared(position.ClrType).ShouldBe(["Move"]);
        position.ClrType.GetProperty("Move")!.PropertyType.ShouldBe(move.ClrType);
        position.MemberOf(1, "Move").ShouldBe("OwnerId");
        var child = position.New();
        var owner = Guid.NewGuid();
        child.SetValue("Move", owner);
        child.OwnerId.ShouldBe(owner);
    }

    [Fact]
    public void A_record_of_an_old_version_reads_the_column_its_version_wrote()
    {
        var set = Build(Publish("Move", "Moves",
            Definition(Number, Volume with { Type = DynamicPropertyType.Text }, Reference(10, "Customer", "Users")),
            Definition(Number, Volume, Reference(10, "Customer", "Groups")))).Find("Move")!;
        var (textColumn, numberColumn) = (set.Columns.Single(c => c.Name == "Volume"), set.Columns.Single(c => c.PropertyId == Volume.Id && c.Name != "Volume"));

        // the column the current version does not use keeps a member of its own
        set.Members[numberColumn.Id].ShouldBe("Volume");
        var old = set.Members[textColumn.Id];
        old.ShouldNotBe("Volume");
        set.ClrType.GetProperty(old)!.PropertyType.ShouldBe(typeof(string));
        set.ClrType.GetProperty("Volume")!.PropertyType.ShouldBe(typeof(decimal?));
        set.MemberOf(1, "Volume").ShouldBe(old);
        set.MemberOf(2, "Volume").ShouldBe("Volume");

        var record = set.New(version: 1);
        record.SetValue("Volume", "a lot");
        record.GetValue("Volume").ShouldBe("a lot");
        set.ClrType.GetProperty("Volume")!.GetValue(record).ShouldBeNull();
        record.SchemaVersion = 2;
        record.GetValue("Volume").ShouldBeNull();

        // a reference of a version before: its key, no navigation
        var key = set.MemberOf(1, "Customer")!;
        key.ShouldNotBe("CustomerId");
        set.ClrType.GetProperty(key)!.PropertyType.ShouldBe(typeof(Guid?));
        Declared(set.ClrType).Length.ShouldBe(5);
    }

    [Fact]
    public void A_schema_that_cannot_be_read_is_left_out_and_the_others_work()
    {
        var newer = Publish("Newer", "Newers", Definition(Number));
        newer.Versions[0].Definition = newer.Versions[0].Definition.Replace("\"format\":1", "\"format\":99", StringComparison.Ordinal);
        var broken = Publish("Broken", "Brokens", Definition(Number));
        broken.Versions[0].Definition = "{";
        var columns = Publish("Columns", "ColumnSets", Definition(Number));
        columns.Schema.Columns = "nothing";
        var unpublished = (new DynamicSchema { Key = "Draft", EntitySet = "Drafts" }, (IReadOnlyList<DynamicSchemaVersion>)[]);

        var snapshot = Build(newer, broken, columns, unpublished, Publish("Move", "Moves", Definition(Number, Reference(10, "Newer", "Newer"), Reference(11, "Broken", "Broken", belongsTo: true))));

        snapshot.Sets.Select(s => s.Schema.Key).ShouldBe(["Move"]);
        snapshot.Failures.Select(f => (f.Key, f.Error.Code)).ShouldBe(
            [("Newer", "dynamic.definition_newer"), ("Broken", "dynamic.definition_invalid"), ("Columns", "dynamic.definition_invalid"), ("Draft", "dynamic.definition_invalid")]);
        // a reference to a schema that is not there is its key
        Declared(snapshot.Find("Move")!.ClrType).ShouldBe(["Number", "NewerId"]);
        snapshot.Find("Move")!.MemberOf(1, "Broken").ShouldBe("OwnerId");
    }
}
