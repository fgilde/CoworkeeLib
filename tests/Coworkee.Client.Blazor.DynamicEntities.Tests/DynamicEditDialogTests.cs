using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Fields;
using Coworkee.Client.Blazor.DynamicEntities.Components;
using Coworkee.Client.Blazor.DynamicEntities.Runtime;
using Coworkee.Contracts.DynamicEntities;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using MudBlazor.Extensions.Components.ObjectEdit;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests;

public sealed class DynamicEditDialogTests : DynamicTestBase
{
    private static readonly Guid Id = Guid.Parse("6f1b7c1e-3a59-4c43-9d55-0d7c3f0c2a11");

    private readonly IRenderedComponent<MudDialogProvider> _dialogs;
    private readonly List<(string Set, Guid? Id, DynamicRecordRequest Request, uint? Token)> _saves = [];
    private Task<bool> _shown = Task.FromResult(false);

    public DynamicEditDialogTests()
    {
        Render<MudPopoverProvider>();
        _dialogs = Render<MudDialogProvider>();
        Api.CreateRecordAsync(default!, default!, default).ReturnsForAnyArgs(call =>
        {
            _saves.Add((call.ArgAt<string>(0), null, call.ArgAt<DynamicRecordRequest>(1), null));
            return Stored(2);
        });
        Api.UpdateRecordAsync(default!, default, default!, default, default).ReturnsForAnyArgs(call =>
        {
            _saves.Add((call.ArgAt<string>(0), call.ArgAt<Guid>(1), call.ArgAt<DynamicRecordRequest>(2), call.ArgAt<uint?>(3)));
            return Stored(1);
        });
    }

    private static DynamicRecordDto Stored(int version, params DynamicProblemDto[] warnings) => new(Id, version, 7, "M-1", null, new Dictionary<string, JsonElement>
    {
        ["Number"] = JsonSerializer.SerializeToElement("M-1"), ["Volume"] = JsonSerializer.SerializeToElement(7), ["Note"] = JsonSerializer.SerializeToElement("fragile"),
    }, warnings);

    /// <summary>Opens the dialog for a new record, or for the stored one of <paramref name="version"/>.</summary>
    private async Task OpenAsync(int? version = null, Guid? ownerId = null, string set = "Moves")
    {
        var found = (await Client.SetAsync(set))!;
        DynamicRow? row = null;
        if (version is { } stored)
        {
            Api.GetRecordAsync(found.Schema.EntitySet, Id, Arg.Any<CancellationToken>()).Returns(Stored(stored));
            row = Client.Row(found, Stored(stored));
        }

        _shown = await _dialogs.InvokeAsync(() => Task.FromResult(Services.GetRequiredService<DynamicEditDialog>().ShowAsync(found, row, ownerId)));
        await Task.WhenAny(_shown, Task.Delay(200, Xunit.TestContext.Current.CancellationToken));
        _shown.Exception?.ToString().ShouldBeNull();
        _dialogs.WaitForAssertion(() => _dialogs.Find("form"));
    }

    private IRenderedComponent<DynamicField> Field(string name) => _dialogs.FindComponents<DynamicField>().Single(f => f.Instance.Name == name);

    private string[] Shown() => [.. _dialogs.FindComponents<DynamicField>().Select(f => f.Instance.Name)];

    private Task TypeAsync(string name, string? text)
    {
        var input = Field(name).FindComponent<MudTextField<string>>();
        return _dialogs.InvokeAsync(() => input.Instance.ValueChanged.InvokeAsync(text));
    }

    private Task NumberAsync(string name, decimal? number)
    {
        var input = Field(name).FindComponent<MudNumericField<decimal?>>();
        return _dialogs.InvokeAsync(() => input.Instance.ValueChanged.InvokeAsync(number));
    }

    private Task SubmitAsync() => _dialogs.Find("form").SubmitAsync();

    [Theory]
    [InlineData(DynamicGroupingStyle.Line, GroupingStyle.Flat)]
    [InlineData(DynamicGroupingStyle.Tabs, GroupingStyle.Tabs)]
    [InlineData(DynamicGroupingStyle.Dock, GroupingStyle.DockPanel)]
    public async Task Groups_render_by_the_schemas_grouping_style(DynamicGroupingStyle style, GroupingStyle expected)
    {
        Described[0] = Schemas.Move(style);

        await OpenAsync();

        _dialogs.FindComponent<MudExObjectEditDialog<object>>().Instance.GroupingStyle.ShouldBe(expected);
        // the two groups of the schema under their titles, the properties in the order of their groups
        _dialogs.WaitForAssertion(() => _dialogs.Markup.ShouldContain("General"));
        _dialogs.Markup.ShouldContain("More details");
        _dialogs.FindAll(".mud-tabs").Count.ShouldBe(style == DynamicGroupingStyle.Tabs ? 1 : 0);
        if (style == DynamicGroupingStyle.Tabs)
        {
            _dialogs.FindAll(".mud-tab").Select(t => t.TextContent.Trim()).ShouldBe(["General", "More details"]);
        }
        else if (style == DynamicGroupingStyle.Line)
        {
            // a property that shows in no dialog has no input; money has two
            Shown().ShouldBe(["Number", "Volume", "Customer", "Reference", "Price", "PriceCurrency", "Day", "Total", "Secret"]);
        }
    }

    [Fact]
    public async Task A_new_record_starts_with_the_defaults_and_is_created_with_what_has_a_value()
    {
        await OpenAsync();
        Field("Day").FindComponent<MudDatePicker>().Instance.Date.ShouldBe(new DateTime(2026, 12, 18));
        // a required property has its marker, the title of a property is its label
        Field("Number").Find("label").TextContent.ShouldContain("Number");
        Field("Number").FindComponent<MudTextField<string>>().Instance.Required.ShouldBeTrue();

        await TypeAsync("Number", "M-2");
        await NumberAsync("Volume", 5);
        await SubmitAsync();

        (await _shown.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken)).ShouldBeTrue();
        var (set, id, request, _) = _saves.ShouldHaveSingleItem();
        (set, id, request.OwnerId).ShouldBe(("Moves", null, null));
        // what has no value is not named: its default applies on the server
        request.Values.Keys.ShouldBe(["Number", "Volume", "Day"], ignoreOrder: true);
        (request.Values["Number"].GetString(), request.Values["Volume"].GetDecimal(), request.Values["Day"].GetString()).ShouldBe(("M-2", 5m, "2026-12-18"));
    }

    [Fact]
    public async Task A_record_on_an_old_version_shows_the_properties_of_its_version()
    {
        await OpenAsync(version: 1);

        Shown().ShouldBe(["Number", "Volume", "Customer", "Note"]);
        Field("Note").FindComponent<MudTextField<string>>().Instance.Value.ShouldBe("fragile");
        // the volume of version 1 is an integer in its old column
        Field("Volume").FindComponent<MudNumericField<long?>>().Instance.Value.ShouldBe(7);

        await TypeAsync("Note", "very fragile");
        await SubmitAsync();

        (await _shown.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken)).ShouldBeTrue();
        var (set, id, request, token) = _saves.ShouldHaveSingleItem();
        (set, id, token).ShouldBe(("Moves", Id, 7u));
        // by the names of the record's version, every value of it (the server takes the value a property has as no write)
        request.Values.Keys.ShouldBe(["Number", "Volume", "Note", "Customer"], ignoreOrder: true);
        (request.Values["Note"].GetString(), request.Values["Volume"].GetInt64()).ShouldBe(("very fragile", 7));
    }

    [Fact]
    public async Task A_server_error_lands_on_its_property_and_the_dialog_stays_open()
    {
        Api.CreateRecordAsync(default!, default!, default).ThrowsAsyncForAnyArgs(new ApiException(400, "dynamic.range", new Dictionary<string, string[]>
        {
            ["Volume"] = ["The value is out of range."],
        }));
        await OpenAsync();
        await NumberAsync("Volume", 500);

        await SubmitAsync();

        _dialogs.WaitForAssertion(() => Field("Volume").Markup.ShouldContain("The value is out of range."));
        Field("Number").Markup.ShouldNotContain("out of range");
        // the dialog says it too, with the title of the property
        _dialogs.Markup.ShouldContain("Volume: The value is out of range.");
        _shown.IsCompleted.ShouldBeFalse();

        // changed: the message goes; saved with a warning: the dialog closes and the warning shows
        await NumberAsync("Volume", 50);
        Field("Volume").Markup.ShouldNotContain("out of range");
        Api.CreateRecordAsync(default!, default!, default).ReturnsForAnyArgs(Stored(2, new DynamicProblemDto("dynamic.required", "A value is required.", "Reference")));
        await SubmitAsync();

        (await _shown.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken)).ShouldBeTrue();
        var warning = Services.GetRequiredService<ISnackbar>().ShownSnackbars.ShouldHaveSingleItem();
        (warning.Severity, warning.Message.ToString()).ShouldBe((Severity.Warning, "Reference: A value is required."));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_formula_property_and_one_without_write_permission_are_read_only(bool maySecret)
    {
        if (maySecret)
        {
            Granted.Add(Schemas.SecretPermission);
        }

        await OpenAsync();

        Field("Total").FindComponent<MudNumericField<decimal?>>().Instance.Disabled.ShouldBeTrue();
        Field("Secret").FindComponent<MudTextField<string>>().Instance.Disabled.ShouldBe(!maySecret);
        Field("Number").FindComponent<MudTextField<string>>().Instance.Disabled.ShouldBeFalse();
    }

    [Fact]
    public async Task A_schema_that_changed_under_the_save_is_followed_and_the_save_sent_once_more()
    {
        var changed = new ApiException(409, "dynamic.schema_changed", null, "The schema changed.");
        Api.UpdateRecordAsync(default!, default, default!, default, default).ReturnsForAnyArgs(_ => throw changed, _ => Stored(1));
        await OpenAsync(version: 1);
        var before = DescriptionCalls;

        await SubmitAsync();

        (await _shown.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken)).ShouldBeTrue();
        DescriptionCalls.ShouldBe(before + 1);
        await Api.ReceivedWithAnyArgs(2).UpdateRecordAsync(default!, default, default!, default, default);
    }

    [Fact]
    public async Task A_schema_that_keeps_changing_is_told_in_plain_words()
    {
        Api.UpdateRecordAsync(default!, default, default!, default, default).ThrowsAsyncForAnyArgs(new ApiException(409, "dynamic.schema_changed", null, "dynamic.schema_changed"));
        await OpenAsync(version: 1);

        await SubmitAsync();

        _dialogs.WaitForAssertion(() => _dialogs.Markup.ShouldContain("The schema changed while you were editing. Close the dialog and open the record again."));
        _dialogs.Markup.ShouldNotContain("dynamic.schema_changed");
        _shown.IsCompleted.ShouldBeFalse();
    }

    [Fact]
    public async Task What_a_record_belongs_to_is_chosen_only_for_a_new_record_without_an_owner()
    {
        Described.Add(Schemas.Contact());
        var owner = Guid.NewGuid();

        // under its owner: the page says what it belongs to
        await OpenAsync(ownerId: owner, set: "Contacts");
        Shown().ShouldBe(["Name"]);
        await TypeAsync("Name", "Ada");
        await SubmitAsync();
        (await _shown.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken)).ShouldBeTrue();
        _saves.ShouldHaveSingleItem().Request.OwnerId.ShouldBe(owner);

        // on its own: the dialog asks, with the records of the owner's set
        await OpenAsync(set: "Contacts");
        Shown().ShouldBe(["Name", "Customer"]);
        Field("Customer").FindComponent<ReferencePicker>().Find("[data-testid='picker-Customers']");
    }

    [Fact]
    public async Task A_record_that_is_gone_is_told_and_no_dialog_opens()
    {
        var set = (await Client.SetAsync("Moves"))!;
        Api.GetRecordAsync("Moves", Id, Arg.Any<CancellationToken>()).ThrowsAsync(new ApiException(404, "dynamic.record_not_found", null, "There is no such record."));

        (await _dialogs.InvokeAsync(() => Services.GetRequiredService<DynamicEditDialog>().ShowAsync(set, Client.Row(set, Stored(2))))).ShouldBeFalse();

        _dialogs.FindAll("form").ShouldBeEmpty();
        Services.GetRequiredService<ISnackbar>().ShownSnackbars.ShouldHaveSingleItem().Message.ToString().ShouldBe("There is no such record.");
    }

    [Fact]
    public async Task A_record_someone_else_changed_is_never_saved_over_and_the_user_chooses_to_load_it_again()
    {
        // the server: a change with the token of the record as it is, else a conflict
        var theirs = Stored(1) with { ConcurrencyToken = 8, Values = new Dictionary<string, JsonElement>(Stored(1).Values) { ["Number"] = JsonSerializer.SerializeToElement("M-9") } };
        Api.UpdateRecordAsync(default!, default, default!, default, default).ReturnsForAnyArgs(call =>
        {
            _saves.Add((call.ArgAt<string>(0), call.ArgAt<Guid>(1), call.ArgAt<DynamicRecordRequest>(2), call.ArgAt<uint?>(3)));
            return call.ArgAt<uint?>(3) == theirs.ConcurrencyToken
                ? theirs
                : throw new ApiException(409, "concurrency.conflict", null, "The record was changed by someone else meanwhile. Load it again.");
        });
        _saves.Clear();
        await OpenAsync(version: 1);
        Api.GetRecordAsync("Moves", Id, Arg.Any<CancellationToken>()).Returns(theirs);
        await TypeAsync("Number", "mine");

        // the question says what loading again costs; "Cancel" keeps the dialog with what was typed
        _ = SubmitAsync();
        _dialogs.WaitForAssertion(() => _dialogs.Markup.ShouldContain("Someone else changed this record meanwhile. Loading it again discards what you changed here."));
        // the last "Cancel": the one of the question, not the one of the edit dialog under it
        await _dialogs.FindAll("button").Last(b => b.TextContent.Trim() == "Cancel").ClickAsync(new());
        _dialogs.WaitForAssertion(() => _dialogs.Markup.ShouldContain("The record was changed by someone else meanwhile. Load it again."));
        _dialogs.Markup.ShouldNotContain("concurrency.conflict");
        Field("Number").FindComponent<MudTextField<string>>().Instance.Value.ShouldBe("mine");
        _shown.IsCompleted.ShouldBeFalse();

        // "Reload": the record as it is now, with its token
        _ = SubmitAsync();
        _dialogs.WaitForAssertion(() => _dialogs.FindAll("button").ShouldContain(b => b.TextContent.Trim() == "Reload"));
        await _dialogs.FindAll("button").First(b => b.TextContent.Trim() == "Reload").ClickAsync(new());
        _dialogs.WaitForAssertion(() => Field("Number").FindComponent<MudTextField<string>>().Instance.Value.ShouldBe("M-9"));

        await TypeAsync("Number", "mine again");
        await SubmitAsync();

        (await _shown.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken)).ShouldBeTrue();
        // nothing went over their change: the two saves with the old token were refused
        _saves.Select(s => s.Token).ShouldBe([7u, 7u, 8u]);
        _saves[^1].Request.Values["Number"].GetString().ShouldBe("mine again");
    }

    [Fact]
    public async Task A_default_the_user_emptied_is_sent_as_no_value_so_the_server_does_not_put_it_back()
    {
        await OpenAsync();
        await TypeAsync("Number", "M-2");
        var day = Field("Day").FindComponent<MudDatePicker>();
        await _dialogs.InvokeAsync(() => day.Instance.DateChanged.InvokeAsync(null));
        await SubmitAsync();

        (await _shown.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken)).ShouldBeTrue();
        var request = _saves.ShouldHaveSingleItem().Request;
        request.Values.Keys.ShouldBe(["Number", "Day"], ignoreOrder: true);
        request.Values["Day"].ValueKind.ShouldBe(JsonValueKind.Null);
    }

    private static readonly Guid Germany = Guid.Parse("0a6c3d1e-0000-4000-8000-000000000001");
    private static readonly Guid Gone = Guid.Parse("0a6c3d1e-0000-4000-8000-000000000002");

    private static DynamicPropertyDefinition Country => Schemas.Property(40, "Country", DynamicPropertyType.ValueList) with { Group = "More", Order = 9, ValueList = "Countries" };

    private static DynamicPropertyDefinition Rent => Schemas.Property(41, "Rent", DynamicPropertyType.TimeSeries) with { Group = "More", Order = 10, TimeSeries = new("Day", "Day") };

    private static DynamicValueListDescriptionDto Countries => new("Countries", new Dictionary<string, string> { ["en"] = "Countries" },
    [
        new(Germany, "Germany", new Dictionary<string, string> { ["en"] = "Germany", ["de"] = "Deutschland" }, null, null),
        new(Gone, "Yugoslavia", new Dictionary<string, string>(), null, new DateOnly(1992, 4, 27)),
    ]);

    private readonly List<DynamicComputeRequest> _computed = [];

    private void Compute(Func<DynamicComputeRequest, DynamicComputeDto> answer) =>
        Api.ComputeAsync(default!, default!, default).ReturnsForAnyArgs(call =>
        {
            var request = call.ArgAt<DynamicComputeRequest>(1);
            _computed.Add(request);
            return answer(request);
        });

    [Fact]
    public async Task A_computed_property_follows_the_values_typed_and_is_never_sent()
    {
        Compute(request => new(
            new Dictionary<string, JsonElement> { ["Total"] = JsonSerializer.SerializeToElement(request.Values.TryGetValue("Volume", out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDecimal() * 2 : 0) },
            new Dictionary<string, IReadOnlyList<string>>(), []));
        await OpenAsync();
        // asked once when the dialog opens
        await EventuallyAsync(() => _computed.Count == 1, "the first computation");

        await NumberAsync("Volume", 7);

        _dialogs.WaitForAssertion(() => Field("Total").FindComponent<MudNumericField<decimal?>>().Instance.Value.ShouldBe(14m));
        _computed[^1].Values["Volume"].GetDecimal().ShouldBe(7);
        _computed.ShouldAllBe(r => !r.Values.ContainsKey("Total"));
        await TypeAsync("Number", "M-3");
        await SubmitAsync();

        (await _shown.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken)).ShouldBeTrue();
        _saves.ShouldHaveSingleItem().Request.Values.ShouldNotContainKey("Total");
    }

    [Fact]
    public async Task A_formula_the_server_cannot_compute_shows_at_its_property()
    {
        Compute(_ => new(new Dictionary<string, JsonElement>(), new Dictionary<string, IReadOnlyList<string>>(),
            [new DynamicProblemDto("dynamic.formula_error", "The formula divides by zero.", "Total")]));

        await OpenAsync();

        _dialogs.WaitForAssertion(() => Field("Total").Markup.ShouldContain("The formula divides by zero."));
    }

    [Fact]
    public async Task A_value_list_offers_its_valid_values_by_title_and_saves_the_key()
    {
        Described[0] = Schemas.Move(DynamicGroupingStyle.Line, Country) with { ValueLists = [Countries] };
        await OpenAsync();

        var select = Field("Country").FindComponent<FieldInput>();
        select.Instance.Choices!.Select(c => c.Label).ShouldBe(["Germany"]);
        await _dialogs.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync(Germany.ToString()));
        await TypeAsync("Number", "M-4");
        await SubmitAsync();

        (await _shown.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken)).ShouldBeTrue();
        _saves.ShouldHaveSingleItem().Request.Values["Country"].GetGuid().ShouldBe(Germany);
    }

    [Fact]
    public async Task A_time_series_has_an_input_per_month_of_its_period()
    {
        Described[0] = Schemas.Move(DynamicGroupingStyle.Line, Rent);
        Compute(_ => new(new Dictionary<string, JsonElement>(), new Dictionary<string, IReadOnlyList<string>> { ["Rent"] = ["2026-01", "2026-02"] }, []));
        await OpenAsync();

        _dialogs.WaitForAssertion(() => Field("Rent").FindAll("[data-month]").Count.ShouldBe(2));
        var january = Field("Rent").FindComponents<MudNumericField<decimal?>>().First();
        await _dialogs.InvokeAsync(() => january.Instance.ValueChanged.InvokeAsync(1200m));
        Field("Rent").Find("[data-testid='time-series-total']").TextContent.ShouldContain("1200");
        await TypeAsync("Number", "M-5");
        await SubmitAsync();

        (await _shown.WaitAsync(TimeSpan.FromSeconds(5), Xunit.TestContext.Current.CancellationToken)).ShouldBeTrue();
        _saves.ShouldHaveSingleItem().Request.Values["Rent"].GetString().ShouldBe("""{"2026-01":1200}""");
    }
}
