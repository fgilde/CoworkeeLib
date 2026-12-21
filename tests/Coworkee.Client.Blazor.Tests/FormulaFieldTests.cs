using Bunit;
using Coworkee.Client.Blazor.Components.Fields;
using Coworkee.Contracts.Data;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;

namespace Coworkee.Client.Blazor.Tests;

/// <summary>The formula editor: completion of names, references, collections and functions, the check with the nearest name, the field explorer and "map by name".</summary>
public sealed class FormulaFieldTests : ClientTestBase
{
    private static readonly FormulaFieldDto[] Fields =
    [
        new("Number", "Text"),
        new("PortOfLoading", "Port", FormulaFieldKind.Reference),
        new("PortOfLoading.UnLoCode", "Text"),
        new("PortOfLoading.Name", "Text"),
        new("Containers", "ShipmentContainer", FormulaFieldKind.Collection),
        new("Containers.Weight", "Number"),
    ];

    private readonly IRenderedComponent<MudPopoverProvider> _popovers;
    private string? _value;

    public FormulaFieldTests()
    {
        // the cursor stands at the end of what was typed
        JSInterop.SetupModule("./_content/Coworkee.Client.Blazor/coworkee.js").Setup<int>("formulaCaret", _ => true).SetResult(int.MaxValue);
        _popovers = Render<MudPopoverProvider>();
    }

    private IRenderedComponent<FormulaField> RenderField(string? value = null) =>
        Render<FormulaField>(p => p.Add(f => f.Value, value).Add(f => f.Fields, Fields).Add(f => f.Label, "Formula").Add(f => f.ValueChanged, v => _value = v));

    private string[] Suggestions() => [.. _popovers.FindAll("[data-testid='formula-suggestion'] .cw-formula-item-name").Select(e => e.TextContent)];

    private static async Task TypeAsync(IRenderedComponent<FormulaField> field, string text)
    {
        await field.InvokeAsync(() => field.Find("input").Input(text));
    }

    private static Task KeyAsync(IRenderedComponent<FormulaField> field, string key) => field.InvokeAsync(() => field.Instance.Key(key));

    [Fact]
    public async Task A_brace_lists_the_names_a_reference_continues_with_its_members_and_a_collection_becomes_children()
    {
        var field = RenderField();

        await TypeAsync(field, "{Po");
        _popovers.WaitForAssertion(() => Suggestions().ShouldBe(["PortOfLoading"]));
        field.Find("[data-testid='formula-field']").GetAttribute("data-completing").ShouldBe("true");

        await KeyAsync(field, "Enter");
        _value.ShouldBe("{PortOfLoading.");
        _popovers.WaitForAssertion(() => Suggestions().ShouldBe(["UnLoCode", "Name"]));

        await KeyAsync(field, "ArrowDown");
        await KeyAsync(field, "Tab");
        _value.ShouldBe("{PortOfLoading.Name}");
        Suggestions().ShouldBeEmpty();

        await TypeAsync(field, "{PortOfLoading.Name} + {cont");
        _popovers.WaitForAssertion(() => Suggestions().ShouldBe(["Containers"]));
        await KeyAsync(field, "Enter");
        _value.ShouldBe("{PortOfLoading.Name} + children(\"Containers\")");

        // Esc closes the list; Ctrl+Space opens it again
        await TypeAsync(field, "{");
        _popovers.WaitForAssertion(() => Suggestions().ShouldBe(["Number", "PortOfLoading", "Containers"]));
        await KeyAsync(field, "Escape");
        Suggestions().ShouldBeEmpty();
        field.Find("[data-testid='formula-field']").GetAttribute("data-completing").ShouldBe("false");
        await KeyAsync(field, "Open");
        _popovers.WaitForAssertion(() => Suggestions().Length.ShouldBe(3));
    }

    [Fact]
    public async Task A_word_lists_the_functions_with_their_signatures_and_a_set_in_children_the_collections()
    {
        var field = RenderField();

        await TypeAsync(field, "rou");
        _popovers.WaitForAssertion(() => Suggestions().ShouldBe(["round"]));
        _popovers.Find("[data-testid='formula-suggestion'] .cw-formula-item-type").TextContent.ShouldBe("round(number, digits)");
        _popovers.Find("[data-testid='formula-suggestion-description']").TextContent.ShouldContain("rounded");
        await KeyAsync(field, "Enter");
        _value.ShouldBe("round(");

        await TypeAsync(field, "sum(children(\"C");
        _popovers.WaitForAssertion(() => Suggestions().ShouldBe(["Containers"]));
        await KeyAsync(field, "Enter");
        _value.ShouldBe("sum(children(\"Containers\")");

        // a word no function starts with (and, or) opens nothing
        await TypeAsync(field, "{Number} > 1 an");
        Suggestions().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("{Numbr} & 'x'", "{Numbr} does not exist. Did you mean {Number}?")]
    [InlineData("{PortOfLoading.Code}", "{PortOfLoading.Code} does not exist.")]
    [InlineData("{PortOfLoading.Nme}", "Did you mean {PortOfLoading.Name}?")]
    [InlineData("roud({Number})", "There is no function roud. Did you mean round?")]
    [InlineData("round()", "round is called as round(number, digits).")]
    [InlineData("sum(children(\"Container\").Weight)", "No records of Container belong here. Did you mean Containers?")]
    [InlineData("sum(children(\"Containers\").Wieght)", "Containers has no Wieght. Did you mean Weight?")]
    [InlineData("{Number} *", "The formula cannot be read.")]
    public void A_formula_is_checked_as_it_is_typed_with_the_nearest_name(string formula, string message)
    {
        var field = RenderField(formula);

        field.Find(".mud-input-helper-text").TextContent.ShouldContain(message);
    }

    [Theory]
    [InlineData("{PortOfLoading.UnLoCode} & \"-\" & {Number}")]
    [InlineData("count(children(\"Containers\")) + sum(children(\"Containers\").Weight)")]
    [InlineData("{PortOfLoading}")]
    public void A_formula_that_names_what_exists_has_no_problem(string formula) =>
        RenderField(formula).FindAll(".mud-input-error").ShouldBeEmpty();

    [Fact]
    public async Task A_half_typed_formula_shows_no_problem_while_the_list_is_open_and_its_problem_once_it_closes()
    {
        var field = Render<FormulaField>(p => p.Add(f => f.Value, "{Number} * {Po").Add(f => f.Fields, Fields).Add(f => f.Label, "Formula"));

        await KeyAsync(field, "Open");
        _popovers.WaitForAssertion(() => Suggestions().ShouldBe(["PortOfLoading"]));
        field.FindAll(".mud-input-error").ShouldBeEmpty();

        await KeyAsync(field, "Escape");
        field.WaitForAssertion(() => field.Find(".mud-input-helper-text").TextContent.ShouldContain("The formula cannot be read."));
    }

    [Fact]
    public async Task The_explorer_shows_the_fields_as_a_tree_searches_them_and_a_click_inserts_at_the_cursor()
    {
        var picked = new List<string>();
        var explorer = Render<FormulaFieldExplorer>(p => p.Add(e => e.Fields, Fields).Add(e => e.OnPick, text => picked.Add(text)));
        string[] Shown() => [.. explorer.FindAll("[data-testid='formula-explorer-field']").Select(e => e.GetAttribute("data-path")!)];

        Shown().ShouldBe(["Number", "PortOfLoading", "Containers"]);
        await explorer.Find("[data-path='Containers'] [data-testid='formula-explorer-toggle']").ClickAsync(new());
        Shown().ShouldBe(["Number", "PortOfLoading", "Containers", "Containers.Weight"]);
        await explorer.Find("[data-path='Containers.Weight']").ClickAsync(new());
        await explorer.Find("[data-path='Containers']").ClickAsync(new());
        picked.ShouldBe(["children(\"Containers\").Weight", "children(\"Containers\")"]);

        explorer.Find("input[data-testid='formula-explorer-search']").Input("unlo");
        Shown().ShouldBe(["PortOfLoading.UnLoCode"]);
        await explorer.Find("[data-path='PortOfLoading.UnLoCode']").ClickAsync(new());
        picked[^1].ShouldBe("{PortOfLoading.UnLoCode}");

        var field = RenderField("1 + ");
        await field.InvokeAsync(() => field.Instance.InsertAsync("{Number}"));
        _value.ShouldBe("1 + {Number}");
    }

    [Fact]
    public void The_completion_works_out_what_is_typed_at_the_cursor_and_keeps_a_closing_bracket_once()
    {
        FormulaAssist.At("{A} + {Po", 9).ShouldBe(new FormulaCompletion(FormulaCompletionKind.Field, 7, "Po"));
        FormulaAssist.At("count(children(\"It", 18).ShouldBe(new FormulaCompletion(FormulaCompletionKind.Collection, 16, "It"));
        FormulaAssist.At("\"a text ro", 10).ShouldBeNull();
        FormulaAssist.At("1 + ro", 6).ShouldBe(new FormulaCompletion(FormulaCompletionKind.Function, 4, "ro"));
        FormulaAssist.At("{A}.x", 5).ShouldBeNull();
        FormulaAssist.At("12", 2).ShouldBeNull();

        var completion = new FormulaCompletion(FormulaCompletionKind.Field, 1, "Po");
        var suggestion = FormulaAssist.Suggest(completion, Fields).ShouldHaveSingleItem();
        FormulaAssist.Apply("{Po} + 1", 3, completion, suggestion with { Insert = "PortOfLoading.UnLoCode}" }).ShouldBe(("{PortOfLoading.UnLoCode} + 1", 24));
    }

    [Fact]
    public void Map_by_name_fills_targets_from_source_values_of_the_same_or_a_similar_name_each_source_once()
    {
        FormulaFieldDto[] source = [new("Code", "Text"), new("Customer_Name", "Text"), new("Volume", "Number"), new("Customer", "Customer", FormulaFieldKind.Reference), new("Id", "Id")];

        var mapped = FormulaAssist.MapByName([("Code", "Code"), ("CustomerName", "Customer name"), ("Size", "Volume (m³)"), ("Reference", "Reference"), ("Id", "Id")], source);

        mapped.ShouldBe(new Dictionary<string, string> { ["Code"] = "{Code}", ["CustomerName"] = "{Customer_Name}", ["Size"] = "{Volume}" }, ignoreOrder: true);
        FormulaAssist.MapByName([("Number", "Number"), ("Nummer", "Nummer")], [new("Number", "Text")]).ShouldBe(new Dictionary<string, string> { ["Number"] = "{Number}" });
    }

    [Fact]
    public void Map_by_name_gives_a_target_that_takes_a_record_the_reference_of_the_same_name_and_no_other_target()
    {
        FormulaFieldDto[] source = [new("Customer", "DemoCustomer", FormulaFieldKind.Reference), new("Carrier", "Carrier", FormulaFieldKind.Reference), new("Status", "Text")];

        var mapped = FormulaAssist.MapByName([("CustomerId", "Customer", true), ("Carriers", "Carriers", true), ("Customer2", "Customer", false), ("Status", "Status", false)], source);

        mapped.ShouldBe(new Dictionary<string, string> { ["CustomerId"] = "{Customer}", ["Status"] = "{Status}" }, ignoreOrder: true);
    }
}
