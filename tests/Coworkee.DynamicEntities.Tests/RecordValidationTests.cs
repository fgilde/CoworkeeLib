using System.Net;
using System.Text.Json;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Identity;
using Coworkee.DynamicEntities.Api;
using Coworkee.DynamicEntities.Domain;
using Coworkee.DynamicEntities.Records;
using static Coworkee.DynamicEntities.Tests.RecordApi;
using static Coworkee.DynamicEntities.Tests.SchemaApi;
using static Coworkee.DynamicEntities.Tests.TestSchemas;

namespace Coworkee.DynamicEntities.Tests;

/// <summary>The rules a version has for the values of its records, and that a record follows the version it has.</summary>
public sealed class RecordValidationTests(DynamicApp app) : IAsyncLifetime
{
    private SetupResultDto _setup = null!;
    private DynamicHost _host = null!;

    public async ValueTask InitializeAsync()
    {
        _setup = await app.SetupAsync();
        _host = await StartAsync(app, _setup);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    // one schema and one host for all cases: a theory would set the installation up once per case
    [Fact]
    public async Task A_value_the_version_refuses_is_named_with_its_code_and_nothing_is_saved()
    {
        await _host.PublishedAsync("Move", "Moves", Definition(
            Property(1, "Number", DynamicPropertyType.Text) with { Required = RequiredMode.Block, Unique = true, MaxLength = 30, Pattern = @"^M-\d+$" },
            Property(2, "Volume", DynamicPropertyType.Number) with { Min = 0, Max = 100 },
            Property(3, "Kind", DynamicPropertyType.Choice) with { Choices = [new("sea", new Dictionary<string, string>()), new("air", new Dictionary<string, string>())] },
            Property(4, "Total", DynamicPropertyType.Number) with { Formula = "{Volume} * 2" },
            Property(5, "Hint", DynamicPropertyType.Text) with { Required = RequiredMode.Warn },
            Property(6, "Day", DynamicPropertyType.Date),
            Property(7, "Count", DynamicPropertyType.Integer),
            Property(8, "Price", DynamicPropertyType.Money),
            Property(9, "Papers", DynamicPropertyType.Files),
            Property(10, "Mail", DynamicPropertyType.Email),
            Property(11, "Site", DynamicPropertyType.Url),
            Property(12, "Call", DynamicPropertyType.Phone)));
        var first = await _host.RecordAsync("Moves", ("Number", "M-1"), ("Volume", 100), ("Kind", "air"), ("Hint", "h"), ("Day", "2026-03-04"), ("Count", "7"), ("Price", 1.5), ("PriceCurrency", "EUR"),
            ("Mail", "jo@acme.test"), ("Site", "https://acme.test/moves?id=1"), ("Call", "+49 (40) 123-456"));
        (first.Values["Day"].GetString(), first.Values["Count"].GetInt64(), first.Values["Price"].GetDecimal(), first.Warnings.Count).ShouldBe(("2026-03-04", 7, 1.5m, 0));
        first.Values.Keys.ShouldNotContain("Papers");

        (Dictionary<string, object?> Values, string Code, string Property)[] cases =
        [
            (Values(("Volume", 1)), RecordValidation.Required, "Number"),
            (Values(("Number", " ")), RecordValidation.Required, "Number"),
            (Values(("Number", "M-2"), ("Volume", -1)), RecordValidation.Range, "Volume"),
            (Values(("Number", "M-2"), ("Volume", 100.5)), RecordValidation.Range, "Volume"),
            (Values(("Number", "M-" + new string('1', 29))), RecordValidation.Length, "Number"),
            (Values(("Number", "X1")), RecordValidation.Pattern, "Number"),
            (Values(("Number", "M-2"), ("Kind", "rail")), RecordValidation.Choice, "Kind"),
            (Values(("Number", "M-1")), RecordValidation.Unique, "Number"),
            (Values(("Number", "M-2"), ("Total", 5)), RecordValidation.ReadOnly, "Total"),
            (Values(("Number", "M-2"), ("Nope", 1)), RecordValidation.UnknownProperty, "Nope"),
            (Values(("Number", "M-2"), ("Papers", "x")), RecordValidation.UnknownProperty, "Papers"),
            (Values(("Number", "M-2"), ("Volume", "much")), RecordValidation.InvalidValue, "Volume"),
            (Values(("Number", "M-2"), ("Volume", true)), RecordValidation.InvalidValue, "Volume"),
            (Values(("Number", 2)), RecordValidation.InvalidValue, "Number"),
            (Values(("Number", "M-2"), ("Day", "tomorrow")), RecordValidation.InvalidValue, "Day"),
            (Values(("Number", "M-2"), ("Count", 1.5)), RecordValidation.InvalidValue, "Count"),
            (Values(("Number", "M-2"), ("PriceCurrency", "EURO")), RecordValidation.Length, "Price"),
            (Values(("Number", "M-2"), ("Kind", new[] { "sea" })), RecordValidation.InvalidValue, "Kind"),
            (Values(("Number", "M-2"), ("Mail", "jo at acme")), RecordValidation.Pattern, "Mail"),
            (Values(("Number", "M-2"), ("Mail", "Jo <jo@acme.test>")), RecordValidation.Pattern, "Mail"),
            (Values(("Number", "M-2"), ("Site", "acme.test")), RecordValidation.Pattern, "Site"),
            (Values(("Number", "M-2"), ("Site", "javascript:alert(1)")), RecordValidation.Pattern, "Site"),
            (Values(("Number", "M-2"), ("Call", "call me")), RecordValidation.Pattern, "Call"),
        ];
        foreach (var (values, code, property) in cases)
        {
            await RecordApi.RefusedAsync(await _host.PostRecordAsync("Moves", values), code, property);
        }

        (await _host.CountAsync("Moves")).ShouldBe(1);

        // a change is checked the same way, the named values only; every problem of one save is in the answer
        await RecordApi.RefusedAsync(await _host.PutRecordAsync("Moves", first.Id, Values(("Volume", 101))), RecordValidation.Range, "Volume");
        await RecordApi.RefusedAsync(await _host.PutRecordAsync("Moves", first.Id, Values(("Number", null))), RecordValidation.Required, "Number");
        var both = await _host.PutRecordAsync("Moves", first.Id, Values(("Number", "X"), ("Volume", -5), ("Hint", "kept?")));
        var errors = JsonDocument.Parse(await both.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).RootElement.GetProperty("errors");
        errors.EnumerateObject().Select(e => e.Name).ShouldBe(["Number", "Volume"], ignoreOrder: true);
        (await _host.RowAsync("Move", first.Id))!.GetValue("Hint").ShouldBe("h");
        // its own unique value is no second one
        (await _host.PutRecordAsync("Moves", first.Id, Values(("Number", "M-1"), ("Volume", 3)))).StatusCode.ShouldBe(HttpStatusCode.OK);

        // required with a warning: saved, and the answer says what is missing, also when it is read later
        var warned = await _host.RecordAsync("Moves", ("Number", "M-3"));
        var warning = warned.Warnings.ShouldHaveSingleItem();
        (warning.Code, warning.Name).ShouldBe((RecordValidation.Required, "Hint"));
        (await OkAsync<DynamicRecordDto>(await _host.Admin.GetAsync($"{RecordsRoot}/Moves/{warned.Id}", TestContext.Current.CancellationToken))).Warnings.Count.ShouldBe(1);
        (await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", warned.Id, Values(("Hint", "now"))))).Warnings.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_record_on_an_old_version_keeps_its_values_and_validates_by_its_version()
    {
        var number = Property(1, "Number", DynamicPropertyType.Text);
        await _host.PublishedAsync("Move", "Moves", Definition(number, Property(2, "Volume", DynamicPropertyType.Text), Property(3, "Note", DynamicPropertyType.Text)));
        var old = await _host.RecordAsync("Moves", ("Number", "M-1"), ("Volume", "abc"), ("Note", "x"));
        // version 2: Volume becomes a required number, Note goes
        await _host.PublishedAsync("Move", "Moves", Definition(number, Property(2, "Volume", DynamicPropertyType.Number) with { Required = RequiredMode.Block, Min = 0 }));

        var changed = await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", old.Id, Values(("Number", "M-1b"))));

        changed.SchemaVersion.ShouldBe(1);
        (changed.Values["Number"].GetString(), changed.Values["Volume"].GetString(), changed.Values["Note"].GetString()).ShouldBe(("M-1b", "abc", "x"));
        var row = (await _host.RowAsync("Move", old.Id))!;
        row.SchemaVersion.ShouldBe(1);
        (row.GetValue("Volume"), row.GetValue("Note")).ShouldBe(("abc", "x"));
        // in the table: the text is in the column the current version no longer uses, the column of the number is empty
        var set = _host.Runtime.Current.Find("Move")!;
        row.GetType().GetProperty(set.MemberOf(1, "Volume")!)!.GetValue(row).ShouldBe("abc");
        set.MemberOf(1, "Volume").ShouldNotBe(set.MemberOf(2, "Volume"));
        row.GetType().GetProperty(set.MemberOf(2, "Volume")!)!.GetValue(row).ShouldBeNull();

        // its version's names and rules stay its own: Note is a property of it, Volume a text
        var noted = await OkAsync<DynamicRecordDto>(await _host.PutRecordAsync("Moves", old.Id, Values(("Note", "y"), ("Volume", "still text"))));
        (noted.SchemaVersion, noted.Values["Note"].GetString(), noted.Values["Volume"].GetString()).ShouldBe((1, "y", "still text"));

        // a record of version 2 has the rules of version 2
        await RecordApi.RefusedAsync(await _host.PostRecordAsync("Moves", Values(("Number", "M-2"))), RecordValidation.Required, "Volume");
        var current = await _host.RecordAsync("Moves", ("Number", "M-2"), ("Volume", 5));
        current.SchemaVersion.ShouldBe(2);
        current.Values.Keys.ShouldBe(["Number", "Volume"], ignoreOrder: true);
        await RecordApi.RefusedAsync(await _host.PutRecordAsync("Moves", current.Id, Values(("Note", "z"))), RecordValidation.UnknownProperty, "Note");
        await RecordApi.RefusedAsync(await _host.PutRecordAsync("Moves", current.Id, Values(("Volume", "abc"))), RecordValidation.InvalidValue, "Volume");
    }

    [Fact]
    public void The_display_is_the_template_filled_with_the_values_of_the_record()
    {
        var set = Build(Publish("Move", "Moves", Definition(
            Property(1, "Number", DynamicPropertyType.Text), Property(2, "Volume", DynamicPropertyType.Number), Property(3, "Day", DynamicPropertyType.Date),
            Reference(4, "Customer", "Customer")))).Find("Move")!;
        DynamicRecord.Describe(set, current: true);
        var record = set.New();
        var customer = Guid.NewGuid();
        record.SetValue("Number", "M-1");
        record.SetValue("Volume", 2.50m);
        record.SetValue("Day", new DateOnly(2026, 3, 4));
        record.SetValue("Customer", customer);
        string? Title(string path, Guid id) => id == customer && path == "Customer.Name" ? "Acme" : null;

        RecordDisplay.Render("{{Number}} - {{ Customer.Name }} ({{Volume}}, {{Day}})", (IDynamicRecord)record, Title).ShouldBe("M-1 - Acme (2.5, 2026-03-04)");
        // what the record or the record it refers to does not have is empty, never the placeholder
        RecordDisplay.Render("{{Nope}}{{Customer.Nope}}{{Number.Name}}|{{Number}}", (IDynamicRecord)record, Title).ShouldBe("|M-1");
        RecordDisplay.Render(new string('x', 600) + "{{Number}}", (IDynamicRecord)record, Title).Length.ShouldBe(DynamicRecord.DisplayLength);
    }
}
