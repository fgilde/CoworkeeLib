using Coworkee.Contracts.Widgets;
using Coworkee.Widgets.Library;

namespace Coworkee.Widgets.Tests;

public sealed class WidgetManifestTests
{
    [Fact]
    public void Cw_record_offers_the_layouts_as_choices_and_the_groups_as_a_value_source()
    {
        var widget = WidgetManifestBuilder.Build(new WidgetRegistry().AddLibraryWidgets()).Widgets.Single(w => w.Tag == "cw-record");

        var layout = widget.Parameters.Single(p => p.Attribute == "layout");
        (layout.Type, layout.Default!.Value.GetString(), string.Join(",", layout.Choices!)).ShouldBe(("enum", "List", "List,Grid,Groups,Tabs"));
        widget.Parameters.Single(p => p.Attribute == "hide-empty-values").Type.ShouldBe("boolean");
        widget.Parameters.Single(p => p.Attribute == "groups").Format.ShouldBe("odata-groups:set");
        widget.CssParts.ShouldBe(["cw-record__field", "cw-record__label", "cw-record__value", "cw-record__grid", "cw-record__groups", "cw-record__group", "cw-record__tabs", "cw-record__tab"]);
    }

    [Fact]
    public void Parameters_become_attributes_with_types_defaults_and_descriptions()
    {
        var registry = new WidgetRegistry().Add<ListWidget>("cw-list", o => o.Title("Orders").Group("Sales").Emits<ShipmentSelected>().Emits<ItemPicked>());

        var manifest = WidgetManifestBuilder.Build(registry);

        manifest.Css.ShouldBe(["css/widgets.css"]);
        manifest.Js.ShouldBe(["/_content/MudBlazor/MudBlazor.min.js"]);
        manifest.Overlay.ShouldBe("cw-overlay");
        var widget = manifest.Widgets.ShouldHaveSingleItem();
        (widget.Tag, widget.Title, widget.Group, widget.Auth, widget.SubmitRequires).ShouldBe(("cw-list", "Orders", "Sales", "ApiKey, Login", "None"));
        widget.CssParts.ShouldBe(["cw-list__title", "cw-list__row"]);

        widget.Parameters.Select(p => p.Name).Order().ShouldBe(["Columns", "Dense", "Group", "Mode", "PageSize", "Striped", "Title"]);
        var pageSize = Parameter(widget, "PageSize");
        (pageSize.Attribute, pageSize.Type, pageSize.Nullable, pageSize.Description).ShouldBe(("page-size", "number", false, "Rows per page"));
        pageSize.Default!.Value.GetInt32().ShouldBe(10);
        Parameter(widget, "Dense").Type.ShouldBe("boolean");
        Parameter(widget, "Striped").ShouldBe(new WidgetParameterDto("Striped", "striped", "boolean", true, null, null, null));
        var mode = Parameter(widget, "Mode");
        (mode.Type, mode.Default!.Value.GetString()).ShouldBe(("enum", "Normal"));
        mode.Choices.ShouldBe(["Normal", "Compact"]);
        mode.ChoiceValues.ShouldBe([0L, 5L]); // the loader sends the number: Blazor reads no enum names from JavaScript
        Parameter(widget, "Columns").ShouldBe(new WidgetParameterDto("Columns", "columns", "json", true, null, null, null));
        Parameter(widget, "Title").Default!.Value.GetString().ShouldBe("Orders");
        Parameter(widget, "Group").ShouldBe(new WidgetParameterDto("Group", "group", "string", true, Parameter(widget, "Group").Description, null, null));

        widget.Events.Select(e => e.Name).ShouldBe(["shipment-selected", "picked"]);
        widget.Events[0].Fields.Select(f => (f.Name, f.Attribute, f.Type, f.Nullable, f.Description))
            .ShouldBe([("Number", "number", "string", false, null), ("At", "at", "json", true, "When the user picked it")]);
    }

    [Fact]
    public void Unsigned_and_small_integers_are_numbers()
    {
        var registry = new WidgetRegistry().Add<ListWidget>("cw-list", o => o.Emits<Counted>());

        WidgetManifestBuilder.Build(registry).Widgets.Single().Events.Single().Fields.Select(f => f.Type).ShouldBe(["number", "number", "number", "number"]);
    }

    // the editors offer the readable sets and the chosen set's properties for these; a key stays guid
    [Fact]
    public void The_library_tables_name_their_set_and_columns_by_format()
    {
        var widgets = WidgetManifestBuilder.Build(new WidgetRegistry().AddLibraryWidgets()).Widgets.ToDictionary(w => w.Tag);

        var table = widgets["cw-data-table"];
        (Parameter(table, "Set").Format, Parameter(table, "Columns").Format).ShouldBe((WidgetFormats.ODataSet, "odata-columns:set"));
        WidgetFormats.ColumnsOf(Parameter(table, "Columns").Format).ShouldBe("set");
        Parameter(table, "Filter").Format.ShouldBeNull();
        var record = widgets["cw-record"];
        (Parameter(record, "Set").Format, Parameter(record, "Fields").Format).ShouldBe((WidgetFormats.ODataSet, "odata-columns:set"));
        WidgetFormats.ColumnsOf(WidgetFormats.ODataSet).ShouldBeNull();
        WidgetFormats.ColumnsOf(WidgetFormats.ODataColumns).ShouldBeNull();
    }

    private sealed record Counted(uint A, ulong B, ushort C, sbyte D);

    private static WidgetParameterDto Parameter(WidgetDto widget, string name) => widget.Parameters.Single(p => p.Name == name);
}
