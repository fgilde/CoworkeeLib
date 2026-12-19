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
            Volume with { Min = 0, Indexed = true, ShowInList = false });

        var second = DynamicTypeBuilder.Build([Publish("Move", "Moves", Definition(Number, Volume), titled)], first, 2);

        second.Find("Move")!.ClrType.ShouldBeSameAs(first.Find("Move")!.ClrType);
        second.Find("Move")!.ShapeHash.ShouldBe(first.Find("Move")!.ShapeHash);
        second.Find("Move")!.Definition(2).Properties[0].Unique.ShouldBeTrue();

        // a facet is declared on the type (the facet builder reads the type): turning one on is a new type
        var faceted = DynamicTypeBuilder.Build([Publish("Move", "Moves", Definition(Number, Volume), titled, Definition(Number, Volume with { Facet = FacetMode.Range }))], second, 3);
        faceted.Find("Move")!.ClrType.ShouldNotBeSameAs(first.Find("Move")!.ClrType);
        Nextended.Core.Facets.FacetRegistry.GetFacets(faceted.Find("Move")!.ClrType).ShouldHaveSingleItem().Facet.Type.ShouldBe(Nextended.Core.Facets.FacetType.Range);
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
        old.Values().Keys.ShouldBe(["Number", "Volume", "Date", "Customer"], ignoreOrder: true);
        old.Values()["Volume"].ShouldBe(5m);
        Should.Throw<ArgumentException>(() => old.SetValue("Nope", 1));
        Should.Throw<ArgumentException>(() => old.GetValue("Notes"));
        Should.Throw<ArgumentException>(() => old.SetValue("Capacity", 1m));

        // the member is the same, the name is the one of the record's version; a record without a version yet has the current one
        var current = set.New();
        current.SetValue("Capacity", 7);
        current.GetValue("Capacity").ShouldBe(7m);
        current.Values().Keys.ShouldBe(["Number", "Capacity", "Date", "Customer", "Notes"], ignoreOrder: true);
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
        // nothing is guessed: no thousands separator, no decimal comma
        Should.Throw<ArgumentException>(() => current.SetValue("Capacity", "2,5"));
        Should.Throw<ArgumentException>(() => current.SetValue("Capacity", "1,000"));
        current.GetValue("Capacity").ShouldBeNull();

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
        record.Values().ShouldBe(new Dictionary<string, object?> { ["Price"] = 12.5m, ["PriceCurrency"] = "EUR", ["Customer"] = null, ["Assignee"] = null }, ignoreOrder: true);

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
    public void A_value_is_never_changed_silently_on_the_way_in()
    {
        var set = Build(Publish("Move", "Moves", Definition(Property(30, "Count", DynamicPropertyType.Integer), Property(31, "At", DynamicPropertyType.DateTime), Volume,
            Property(32, "Done", DynamicPropertyType.Boolean)))).Find("Move")!;
        var record = set.New();

        record.SetValue("Count", 3m);
        record.GetValue("Count").ShouldBe(3L);
        record.SetValue("Count", "-4");
        record.GetValue("Count").ShouldBe(-4L);
        Should.Throw<ArgumentException>(() => record.SetValue("Count", 2.5m));
        Should.Throw<ArgumentException>(() => record.SetValue("Count", 2.5d));
        Should.Throw<ArgumentException>(() => record.SetValue("Count", "2.5"));
        Should.Throw<ArgumentException>(() => record.SetValue("Count", "1,000"));
        record.GetValue("Count").ShouldBe(-4L);
        record.SetValue("Volume", 2.5d);
        record.GetValue("Volume").ShouldBe(2.5m);
        record.SetValue("Volume", "1e2");
        record.GetValue("Volume").ShouldBe(100m);
        record.SetValue("Done", "true");
        record.GetValue("Done").ShouldBe(true);

        // a time without a zone is UTC, wherever the host is
        record.SetValue("At", new DateTime(2026, 12, 18, 8, 0, 0, DateTimeKind.Unspecified));
        record.GetValue("At").ShouldBe(new DateTimeOffset(2026, 12, 18, 8, 0, 0, TimeSpan.Zero));
        record.SetValue("At", "2026-12-18T08:00:00");
        record.GetValue("At").ShouldBe(new DateTimeOffset(2026, 12, 18, 8, 0, 0, TimeSpan.Zero));
    }

    [Fact]
    public void A_record_type_shows_only_the_members_of_its_schema()
    {
        var record = Build(Publish("Move", "Moves", Definition(Number))).Find("Move")!.New();
        record.SetValue("Number", "M-1");

        record.GetType().GetProperty("Schema").ShouldBeNull();
        record.GetType().GetProperty("Values").ShouldBeNull();
        var json = System.Text.Json.JsonSerializer.Serialize(record, record.GetType(), System.Text.Json.JsonSerializerOptions.Web);
        using var document = System.Text.Json.JsonDocument.Parse(json);
        var names = document.RootElement.EnumerateObject().Select(p => p.Name).ToList();
        names.ShouldContain("number");
        names.ShouldNotContain("schema");
        names.ShouldNotContain("values");
        // a version nobody knows here must not break a serializer either
        record.SchemaVersion = 99;
        Should.NotThrow(() => System.Text.Json.JsonSerializer.Serialize(record, record.GetType()));
    }

    [Fact]
    public void A_build_changes_nothing_of_a_type_in_use()
    {
        using var contexts = new Persistence.DynamicContexts();
        var one = Definition(Number, Volume);
        var first = Build(Publish("Move", "Moves", one));
        contexts.Use(first);
        var set = first.Find("Move")!;
        Message(set.New()).ShouldContain("version 1");

        // a candidate of a publish that may still fail: the same type, a version more
        var candidate = DynamicTypeBuilder.Build([Publish("Move", "Moves", one, Definition(Number, Volume with { Min = 0 }))], first, 2);
        candidate.Find("Move")!.ClrType.ShouldBeSameAs(set.ClrType);
        Message(set.New()).ShouldContain("version 1");

        contexts.Use(candidate);
        Message(set.New()).ShouldContain("version 2");

        // a build from a read that is behind takes no version away and moves nothing
        DynamicTypeBuilder.Build([Publish("Move", "Moves", one)], candidate, 3).Find("Move")!.ClrType.ShouldBeSameAs(set.ClrType);
        set.New(version: 2).GetValue("Number").ShouldBeNull();
        Message(set.New()).ShouldContain("version 2");

        static string Message(DynamicRecord record) => Should.Throw<ArgumentException>(() => record.GetValue("Nope")).Message;
    }

    [Fact]
    public async Task Two_snapshots_used_at_once_leave_the_type_with_the_version_of_the_current_one()
    {
        using var contexts = new Persistence.DynamicContexts();
        var one = Definition(Number, Volume);
        var first = Build(Publish("Move", "Moves", one));
        var second = DynamicTypeBuilder.Build([Publish("Move", "Moves", one, Definition(Number, Volume with { Min = 0 }))], first, 2);
        var set = first.Find("Move")!;
        second.Find("Move")!.ClrType.ShouldBeSameAs(set.ClrType);

        for (var round = 0; round < 3000; round++)
        {
            using var start = new Barrier(2);
            await Task.WhenAll(
                Task.Run(() => { start.SignalAndWait(); contexts.Use(first); }, TestContext.Current.CancellationToken),
                Task.Run(() => { start.SignalAndWait(); contexts.Use(second); }, TestContext.Current.CancellationToken));

            // whichever came last: the type names its members by that one
            Should.Throw<ArgumentException>(() => set.New().GetValue("Nope")).Message.ShouldContain($"version {contexts.Current.Find("Move")!.Schema.CurrentVersion}");
        }
    }

    [Fact]
    public void A_shape_that_comes_back_gets_an_assembly_with_a_name_of_its_own()
    {
        var a = Build(Publish("Move", "Moves", Definition(Number)));
        var b = DynamicTypeBuilder.Build([Publish("Move", "Moves", Definition(Number, Volume))], a, 2);
        var again = DynamicTypeBuilder.Build([Publish("Move", "Moves", Definition(Number))], b, 3);

        again.Find("Move")!.ShapeHash.ShouldBe(a.Find("Move")!.ShapeHash);
        new[] { a, b, again }.Select(s => s.Find("Move")!.ClrType.Assembly.GetName().Name).Distinct().Count().ShouldBe(3);
    }

    [Fact]
    public void One_schema_that_cannot_become_a_type_never_stops_the_others()
    {
        var nothing = Publish("Nothing", "Nothings", Definition(Number));
        nothing.Schema.Columns = "null";
        var files = Publish("Filed", "Fileds", Definition(Number));
        files.Schema.Columns = files.Schema.Columns.Replace("\"Text\"", "\"Hologram\"", StringComparison.Ordinal);
        var cased = Publish("move", "LowerMoves", Definition(Number));

        var snapshot = Build(
            nothing,
            files,
            // two properties of one name: two columns, one member
            Publish("Twice", "Twices", Definition(Number, Property(40, "Number", DynamicPropertyType.Text))),
            // a member every record has
            Publish("Base", "Bases", Definition(Property(41, "TenantId", DynamicPropertyType.Text))),
            // no database indexes these
            Publish("Wide", "Wides", Definition(Property(42, "Notes", DynamicPropertyType.LongText) with { Unique = true })),
            Publish("Paid", "Paids", Definition(Property(43, "Price", DynamicPropertyType.Money) with { Indexed = true })),
            Publish("Not a name", "Names", Definition(Number)),
            Publish("Move", "Moves", Definition(Number)),
            cased);

        snapshot.Sets.Select(s => s.Schema.Key).ShouldBe(["Move"]);
        snapshot.Failures.Select(f => f.Key).ShouldBe(["Nothing", "Filed", "Twice", "Base", "Wide", "Paid", "Not a name", "move"]);
        snapshot.Failures.ShouldAllBe(f => f.Error.Code == "dynamic.definition_invalid");
    }

    [Fact]
    public void A_schema_that_cannot_be_read_any_more_stays_as_it_was()
    {
        var customer = Publish("Customer", "Customers", Definition(Property(20, "Name", DynamicPropertyType.Text)));
        var move = Publish("Move", "Moves", Definition(Number, Reference(10, "Customer", "Customer")));
        var first = Build(customer, move);
        var broken = Publish("Customer", "Customers", Definition(Property(20, "Name", DynamicPropertyType.Text)), Definition(Property(20, "Name", DynamicPropertyType.Text), Volume));
        broken.Versions[1].Definition = "{";

        // a newer replica published a version this one cannot read: the set and whoever refers to it go on as they were
        var second = DynamicTypeBuilder.Build([broken, move], first, 2);

        second.Failures.Select(f => (f.Key, f.Error.Code)).ShouldBe([("Customer", "dynamic.definition_invalid")]);
        second.Find("Customer").ShouldBeSameAs(first.Find("Customer"));
        second.Find("Move")!.ClrType.ShouldBeSameAs(first.Find("Move")!.ClrType);
        second.Find("Move")!.ClrType.GetProperty("Customer")!.PropertyType.ShouldBe(second.Find("Customer")!.ClrType);

        // and the same the other way round, as long as what it refers to keeps its type
        var unreadable = Publish("Move", "Moves", Definition(Number, Reference(10, "Customer", "Customer")));
        unreadable.Versions[0].Definition = "{";
        var third = DynamicTypeBuilder.Build([customer, unreadable], first, 2);
        third.Find("Move").ShouldBeSameAs(first.Find("Move"));

        // its type refers to a type the build no longer has: it cannot stay
        var changed = Publish("Customer", "Customers", Definition(Property(20, "Name", DynamicPropertyType.Text)), Definition(Property(20, "Name", DynamicPropertyType.Text), Volume));
        var fourth = DynamicTypeBuilder.Build([changed, unreadable], first, 2);
        fourth.Sets.Select(s => s.Schema.Key).ShouldBe(["Customer"]);
        fourth.Failures.Select(f => f.Key).ShouldBe(["Move"]);
        fourth.Find("Customer")!.ClrType.ShouldNotBe(first.Find("Customer")!.ClrType);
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
