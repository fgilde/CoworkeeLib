using System.Text.Json;
using Bunit;
using Coworkee.Client.Blazor.Api;
using Coworkee.Client.Blazor.Components.Fields;
using Coworkee.Client.Blazor.DynamicEntities.Components.Admin;
using Coworkee.Contracts.DynamicEntities;
using Coworkee.Contracts.Extraction;
using MudBlazor;
using NSubstitute;

namespace Coworkee.Client.Blazor.DynamicEntities.Tests.Admin;

public sealed class PropertyDialogTests : AdminTestBase
{
    private readonly List<DynamicPropertyDefinition> _saved = [];
    private ApiException? _refuse;

    private Task<Task<bool>> OpenAsync(DynamicPropertyDefinition? property = null, DynamicPropertyDefinition? published = null, DynamicSchemaDefinition? definition = null, bool disabled = false,
        bool? picturesDisabled = null) =>
        OpenAsync(() => PropertyDialog.ShowAsync(DialogService, L, new DialogParameters<PropertyDialog>
        {
            { d => d.Definition, definition ?? Definition() },
            { d => d.Property, property },
            { d => d.Group, "Dates" },
            { d => d.PublishedAs, published },
            { d => d.Schemas, new[] { "Customer", "Move" } },
            { d => d.Disabled, disabled },
            { d => d.PicturesDisabled, picturesDisabled },
            { d => d.SchemaKey, "Move" },
            { d => d.Save, changed => _refuse is null ? Task.Run(() => _saved.Add(changed)) : Task.FromException(_refuse) },
        }), "schema-property-dialog");

    private IRenderedComponent<MudTextField<string>> Name => Dialogs.FindComponents<MudTextField<string>>().First(f => f.Instance.Label == "Name");

    private Task TypeNameAsync(string name) => Dialogs.InvokeAsync(() => Name.Instance.ValueChanged.InvokeAsync(name));

    private Task TypeAsync(DynamicPropertyType type) => Dialogs.InvokeAsync(() => Dialogs.FindComponent<MudSelect<DynamicPropertyType>>().Instance.ValueChanged.InvokeAsync(type));

    private IRenderedComponent<MudTextField<string>> FormulaInput => Dialogs.FindComponents<MudTextField<string>>().First(f => f.Instance.Label == "Formula");

    private bool SaveDisabled => Dialogs.Find("[data-testid='schema-property-save']").HasAttribute("disabled");

    private Task SaveAsync() => Dialogs.Find("[data-testid='schema-property-save']").ClickAsync(new());

    [Theory]
    [InlineData("Id", "This name is reserved. Choose another one.")]
    [InlineData("And", "This name is reserved. Choose another one.")]
    [InlineData("order no", "A name is a capital letter followed by up to 59 letters and digits.")]
    [InlineData("volume", "A name is a capital letter")]
    [InlineData("VOLUME", "Another property has this name.")]
    public async Task A_reserved_name_shows_its_error_and_blocks_save(string name, string error)
    {
        await OpenAsync();
        SaveDisabled.ShouldBeTrue();

        await TypeNameAsync(name);

        Dialogs.Find("[data-field='name']").TextContent.ShouldContain(error);
        SaveDisabled.ShouldBeTrue();

        await TypeNameAsync("Weight");
        Dialogs.Find("[data-field='name']").TextContent.ShouldNotContain(error);
        SaveDisabled.ShouldBeFalse();
    }

    [Fact]
    public async Task A_new_property_goes_to_the_end_of_its_group_with_what_was_entered()
    {
        var shown = await OpenAsync();
        await TypeNameAsync("Weight");
        await TypeAsync(DynamicPropertyType.Number);
        var input = Dialogs.FindComponent<FieldInput>();
        input.Instance.Kind.ShouldBe(FieldInputKind.Number);
        await Dialogs.InvokeAsync(() => input.Instance.ValueChanged.InvokeAsync(2.5m));

        await SaveAsync();

        (await Done(shown)).ShouldBeTrue();
        var saved = _saved.ShouldHaveSingleItem();
        (saved.Name, saved.Type, saved.Group, saved.Order, saved.Default!.Value.GetDecimal()).ShouldBe(("Weight", DynamicPropertyType.Number, "Dates", 2, 2.5m));
        saved.Id.ShouldNotBe(Guid.Empty);
    }

    [Fact]
    public async Task Belongs_to_is_disabled_for_a_compiled_target_with_the_reason()
    {
        await OpenAsync(Schemas.Property(7, "Owner", DynamicPropertyType.Reference) with { Reference = new("Users") });
        var belongs = () => Dialogs.FindComponents<MudSwitch<bool>>().First(s => s.Instance.Label == "Belongs to").Instance;

        belongs().Disabled.ShouldBeTrue();
        Dialogs.Find("[data-testid='schema-property-belongs-to-hint']").TextContent.ShouldContain("Only records of a schema can own records");

        // a schema as target: it can be switched on
        await Dialogs.InvokeAsync(() => Dialogs.FindComponent<MudAutocomplete<string>>().Instance.ValueChanged.InvokeAsync("Customer"));
        belongs().Disabled.ShouldBeFalse();
        Dialogs.Find("[data-testid='schema-property-belongs-to-hint']").TextContent.ShouldContain("A record belongs to the record it refers to");
    }

    [Fact]
    public async Task Belongs_to_is_disabled_when_another_property_has_it()
    {
        var definition = Definition(Schemas.Property(8, "Customer", DynamicPropertyType.Reference) with { Reference = new("Customer", true) });

        await OpenAsync(Schemas.Property(7, "Mover", DynamicPropertyType.Reference) with { Reference = new("Move") }, definition: definition);

        Dialogs.FindComponents<MudSwitch<bool>>().First(s => s.Instance.Label == "Belongs to").Instance.Disabled.ShouldBeTrue();
        Dialogs.Find("[data-testid='schema-property-belongs-to-hint']").TextContent.ShouldContain("The records already belong to Customer.");
    }

    [Fact]
    public async Task A_published_propertys_name_is_fixed()
    {
        var volume = Definition().Properties[1];
        var shown = await OpenAsync(volume, published: volume);

        Name.Instance.Disabled.ShouldBeTrue();
        Dialogs.Find("[data-field='name']").TextContent.ShouldContain("The name of a published property is fixed.");
        Dialogs.Find("[data-field='type']").TextContent.ShouldNotContain("adds a new column");

        // its type may change: the dialog says what that means
        await TypeAsync(DynamicPropertyType.Text);
        Dialogs.Find("[data-field='type']").TextContent.ShouldContain("A new type adds a new column. Publishing offers to convert the values.");
        await SaveAsync();
        (await Done(shown)).ShouldBeTrue();
        (_saved[0].Id, _saved[0].Name, _saved[0].Type).ShouldBe((volume.Id, "Volume", DynamicPropertyType.Text));
    }

    [Fact]
    public async Task Every_type_can_be_chosen_and_a_value_list_property_names_its_list()
    {
        var shown = await OpenAsync();
        Dialogs.FindComponents<MudSelectItem<DynamicPropertyType>>().Select(i => i.Instance).ShouldNotContain(i => i.Disabled);
        await TypeNameAsync("Country");
        await TypeAsync(DynamicPropertyType.ValueList);
        // no list chosen yet: nothing to save
        SaveDisabled.ShouldBeTrue();

        await Dialogs.InvokeAsync(() => Dialogs.FindComponents<MudSelect<string>>().Single(s => s.Instance.Label == "Value list").Instance.ValueChanged.InvokeAsync("Countries"));
        await SaveAsync();

        (await Done(shown)).ShouldBeTrue();
        (_saved[0].Type, _saved[0].ValueList, _saved[0].Default).ShouldBe((DynamicPropertyType.ValueList, "Countries", null));
    }

    [Fact]
    public async Task A_time_series_needs_the_dates_of_its_period()
    {
        var shown = await OpenAsync();
        await TypeNameAsync("Rent");
        await TypeAsync(DynamicPropertyType.TimeSeries);
        Dialogs.FindAll("[data-field='default']").ShouldBeEmpty();
        SaveDisabled.ShouldBeTrue();

        MudAutocomplete<string> Input(string id) => Dialogs.FindComponents<MudAutocomplete<string>>().Single(a => a.Instance.UserAttributes.GetValueOrDefault("data-testid") as string == id).Instance;
        await Dialogs.InvokeAsync(() => Input("schema-property-series-from").ValueChanged.InvokeAsync("Day"));
        await Dialogs.InvokeAsync(() => Input("schema-property-series-to").ValueChanged.InvokeAsync("owner.End"));
        await SaveAsync();

        (await Done(shown)).ShouldBeTrue();
        _saved[0].TimeSeries.ShouldBe(new DynamicTimeSeries("Day", "owner.End"));
    }

    [Theory]
    [InlineData("{Volume} *", "The formula cannot be read.")]
    [InlineData("{Weight} * 2", "{Weight} does not exist.")]
    [InlineData("{Volme} * 2", "{Volme} does not exist. Did you mean {Volume}?")]
    [InlineData("rond({Volume})", "There is no function rond. Did you mean round?")]
    public async Task A_formula_is_checked_as_it_is_typed(string formula, string error)
    {
        await OpenAsync(Definition().Properties[1]);

        await Dialogs.InvokeAsync(() => FormulaInput.Instance.ValueChanged.InvokeAsync(formula));

        Dialogs.Find("[data-field='formula']").TextContent.ShouldContain(error);
        await Dialogs.InvokeAsync(() => FormulaInput.Instance.ValueChanged.InvokeAsync("{Volume} * 2"));
        Dialogs.Find("[data-field='formula']").TextContent.ShouldNotContain(error);
    }

    [Fact]
    public async Task A_computed_property_is_never_required_and_a_choice_has_no_formula()
    {
        var shown = await OpenAsync(Definition().Properties[0]);
        await Dialogs.InvokeAsync(() => FormulaInput.Instance.ValueChanged.InvokeAsync("\"M-\" & {Volume}"));
        await SaveAsync();

        (await Done(shown)).ShouldBeTrue();
        (_saved[0].Formula, _saved[0].Required).ShouldBe(("\"M-\" & {Volume}", RequiredMode.No));

        await OpenAsync();
        await TypeAsync(DynamicPropertyType.Choice);
        Dialogs.FindAll("[data-field='formula']").ShouldBeEmpty();
    }

    [Fact]
    public async Task The_space_just_typed_at_the_end_of_a_formula_stays_and_the_saved_formula_is_trimmed()
    {
        var shown = await OpenAsync(Definition().Properties[0]);
        await Dialogs.InvokeAsync(() => FormulaInput.Instance.ValueChanged.InvokeAsync("{Volume} "));

        FormulaInput.Instance.Value.ShouldBe("{Volume} ");
        await Dialogs.InvokeAsync(() => FormulaInput.Instance.ValueChanged.InvokeAsync("{Volume} * 2 "));
        await SaveAsync();

        (await Done(shown)).ShouldBeTrue();
        _saved[0].Formula.ShouldBe("{Volume} * 2");
    }

    [Theory]
    [InlineData("dynamic.default_invalid", "default", "This is no value of the property's type.")]
    [InlineData("dynamic.name_taken", "name", "Another property has this name.")]
    [InlineData("dynamic.range_invalid", "range", "The minimum is above the maximum.")]
    [InlineData("dynamic.index_invalid", "unique", "This type cannot be unique.")]
    public async Task A_refused_draft_shows_the_servers_message_at_its_input_and_the_dialog_stays(string code, string field, string message)
    {
        var volume = Definition().Properties[1] with { Default = JsonSerializer.SerializeToElement(7), Min = 0 };
        _refuse = new ApiException(400, code, new Dictionary<string, string[]> { ["Volume"] = [message] });
        var shown = await OpenAsync(volume);
        Dialogs.FindComponent<FieldInput>().Instance.Value.ShouldBe(7m);

        await SaveAsync();

        Dialogs.WaitForAssertion(() => Dialogs.Find($"[data-field='{field}']").TextContent.ShouldContain(message));
        Dialogs.FindAll("[data-testid='schema-property-problem']").ShouldBeEmpty();
        shown.IsCompleted.ShouldBeFalse();

        // corrected: saved and closed
        _refuse = null;
        await SaveAsync();
        (await Done(shown)).ShouldBeTrue();
    }

    [Fact]
    public async Task A_refusal_about_something_else_shows_under_the_form()
    {
        _refuse = new ApiException(400, "dynamic.display_restricted", new Dictionary<string, string[]> { ["DisplayTemplate"] = ["The display names a property only some may read."] });
        await OpenAsync(Definition().Properties[1]);

        await SaveAsync();

        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-testid='schema-property-problem']").TextContent.ShouldContain("The display names a property only some may read."));
    }

    [Fact]
    public async Task A_schema_that_cannot_change_shows_the_property_without_save()
    {
        await OpenAsync(Definition().Properties[0], disabled: true);

        Dialogs.FindAll("[data-testid='schema-property-save']").ShouldBeEmpty();
        Dialogs.FindComponents<MudTextField<string>>().ShouldAllBe(f => f.Instance.Disabled);
        Dialogs.FindComponent<MudSelect<DynamicPropertyType>>().Instance.Disabled.ShouldBeTrue();
    }

    [Fact]
    public async Task Choices_are_added_changed_and_removed_and_offered_as_default()
    {
        var shown = await OpenAsync(Schemas.Property(7, "Mode", DynamicPropertyType.Choice) with { Choices = [new("sea", new Dictionary<string, string> { ["en"] = "By sea" })] });

        await Dialogs.Find("[data-testid='schema-property-add-choice']").ClickAsync(new());
        var value = Dialogs.FindAll("[data-choice]")[1].QuerySelector("input")!;
        await Dialogs.InvokeAsync(() => Dialogs.FindComponents<MudTextField<string>>().Last(f => f.Instance.Label == "Value").Instance.ValueChanged.InvokeAsync("air"));
        Dialogs.FindComponent<FieldInput>().Instance.Choices!.Select(c => c.Value).ShouldBe(["sea", "air"]);
        value.ShouldNotBeNull();

        await SaveAsync();

        (await Done(shown)).ShouldBeTrue();
        _saved[0].Choices!.Select(c => (c.Value, c.Titles.GetValueOrDefault("en"))).ShouldBe([("sea", "By sea"), ("air", null)]);
    }

    [Fact]
    public async Task Read_from_documents_keeps_the_hints_for_the_ai_and_empty_hints_leave_no_ai_settings()
    {
        var shown = await OpenAsync();
        await TypeNameAsync("Invoice");
        Dialogs.FindAll("[data-testid='schema-property-ai-description']").ShouldBeEmpty();

        await Dialogs.InvokeAsync(() => Dialogs.FindComponents<MudSwitch<bool>>().Single(s => s.Instance.Label == "Read from documents by the import").Instance.ValueChanged.InvokeAsync(true));
        Task Text(string label, string text) => Dialogs.InvokeAsync(() => Dialogs.FindComponents<MudTextField<string>>().Single(f => f.Instance.Label == label).Instance.ValueChanged.InvokeAsync(text));
        await Text("Where the value stands", " top right, after \"Invoice no.\" ");
        await Text("Other names in documents", "Bill number, Rechnungsnr.,");
        await Text("Examples", "RE-2026-001");
        await SaveAsync();

        (await Done(shown)).ShouldBeTrue();
        var ai = _saved.ShouldHaveSingleItem().Ai.ShouldNotBeNull();
        ai.FromDocuments.ShouldBeTrue();
        ai.Description.ShouldBe("top right, after \"Invoice no.\"");
        ai.Aliases.ShouldBe(["Bill number", "Rechnungsnr."]);
        ai.Examples.ShouldBe(["RE-2026-001"]);

        // switched off with nothing else set: the property carries no AI settings
        _saved.Clear();
        shown = await OpenAsync(new DynamicPropertyDefinition(Guid.NewGuid(), "Total", DynamicPropertyType.Number) { Ai = new DynamicPropertyAi { FromDocuments = true } });
        await Dialogs.InvokeAsync(() => Dialogs.FindComponents<MudSwitch<bool>>().Single(s => s.Instance.Label == "Read from documents by the import").Instance.ValueChanged.InvokeAsync(false));
        await SaveAsync();
        (await Done(shown)).ShouldBeTrue();
        _saved.ShouldHaveSingleItem().Ai.ShouldBeNull();
    }

    [Fact]
    public async Task A_property_of_the_code_is_shown_only_but_takes_reference_pictures()
    {
        Api.GetReferenceImagesAsync("Move", Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<DynamicReferenceImageDto>>([]));
        var declared = new DynamicPropertyDefinition(Guid.NewGuid(), "Total", DynamicPropertyType.Number) { Ai = new DynamicPropertyAi { FromDocuments = true } };

        // the schema editor: a property of the code cannot change, its pictures belong to the installation
        await OpenAsync(declared, disabled: true, picturesDisabled: false);
        Dialogs.FindComponents<MudSwitch<bool>>().Single(s => s.Instance.Label == "Read from documents by the import").Instance.Disabled.ShouldBeTrue();
        Dialogs.WaitForAssertion(() => Dialogs.Find("[data-testid='reference-picture-file']"));
        Dialogs.FindComponent<ReferencePictures>().Instance.Disabled.ShouldBeFalse();
    }

    [Fact]
    public async Task Reference_pictures_follow_the_dialog_unless_told_otherwise()
    {
        Api.GetReferenceImagesAsync("Move", Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<DynamicReferenceImageDto>>([]));
        await OpenAsync(new DynamicPropertyDefinition(Guid.NewGuid(), "Total", DynamicPropertyType.Number) { Ai = new DynamicPropertyAi { FromDocuments = true } }, disabled: true);

        Dialogs.FindComponent<ReferencePictures>().Instance.Disabled.ShouldBeTrue();
        Dialogs.FindAll("[data-testid='reference-picture-file']").ShouldBeEmpty();
    }

    [Fact]
    public async Task The_region_of_a_reference_picture_is_typed_from_left_to_right_and_saved_whole()
    {
        var picture = new DynamicReferenceImageDto(Guid.NewGuid(), "Move", Guid.NewGuid(), "old.png", "image/png", null, null);
        Api.GetReferenceImagesAsync("Move", Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<DynamicReferenceImageDto>>([picture]));
        Api.UpdateReferenceImageAsync(default, default!, default).ReturnsForAnyArgs(call => picture with { Region = call.Arg<DynamicReferenceImageRequest>().Region });
        var pictures = Render<ReferencePictures>(p => p.Add(x => x.SchemaKey, "Move").Add(x => x.PropertyId, picture.PropertyId));
        pictures.WaitForAssertion(() => pictures.Find("[data-picture]"));

        // x and y come first: a region without size yet must not drop them
        var fields = pictures.FindComponents<MudNumericField<double?>>();
        foreach (var (field, value) in fields.Zip(new double?[] { 47, 44, 20, 5 }))
        {
            await pictures.InvokeAsync(() => field.Instance.ValueChanged.InvokeAsync(value));
        }

        await pictures.Find("[data-testid='reference-picture-save']").ClickAsync(new());

        await Api.Received(1).UpdateReferenceImageAsync(picture.Id, Arg.Is<DynamicReferenceImageRequest>(r => r.Region == new ExtractionRegion(0.47, 0.44, 0.2, 0.05)), Arg.Any<CancellationToken>());
    }
}
